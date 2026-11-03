using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using F = OniNextgen.Formats.Templates.TriggerVolumeFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-TrigVol (level-objects.md §4): boxes, entry/inside/exit, once and disabled bits, memory, filters, the commands.</summary>
public class TriggerVolumeTests
{
    private static readonly IBrain Idle = new DelegateBrain((_, _) => CombatIntent.None);

    /// <summary>A volume over x 0…20, y 0…30, z 30…50 (unrotated), calling <c>enter</c>, <c>stay</c> and <c>out</c>.</summary>
    internal static TriggerVolumeObject Volume(int id, string name, F flags = F.None, uint mask = 0xFFFFFFFF, int parent = 0,
        Vector3? corner = null, Vector3? size = null, Vector3? rotation = null, string entry = "enter", string inside = "stay",
        string exit = "out") =>
        new((uint)(9000 + id), corner ?? new Vector3(0, 0, 30), rotation ?? Vector3.Zero, name, entry, inside, exit, mask,
            size ?? new Vector3(20, 30, 20), id, parent, flags);

    /// <summary>
    /// The functions write two lines, their kind and the name they got (<c>enter</c>, <c>stay</c>, <c>out</c>, <c>child</c>);
    /// <c>enter</c> then sleeps <paramref name="sleep"/> ticks and writes "woke"; <c>bare</c> takes no name.
    /// </summary>
    private static (LevelWorld World, List<string> Log) World(int sleep = 0, params TriggerVolumeObject[] volumes)
    {
        string wake = sleep > 0 ? $"sleep {sleep}\ndprint(\"woke\")\n" : "";
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            $"func void enter(string who)\n{{\ndprint(\"enter\");\ndprint(who);\n{wake}}}",
            "func void stay(string who) { dprint(\"stay\"); dprint(who); }",
            "func void out(string who) { dprint(\"out\"); dprint(who); }",
            "func void child(string who) { dprint(\"child\"); dprint(who); }",
            "func void bare(void) { dprint(\"bare\"); }",
        }, objects: LevelWorlds.Objects(volumes: volumes)));
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        world.Start();
        return (world, log);
    }

    private static Fighter Dummy(LevelWorld world, string name, Vector3 at, int team = Teams.Syndicate)
    {
        var f = world.Combat.Spawn(CombatDriver.Konoko, at, 0, Idle, team);
        world.Register(f, name, CharacterScripts.None);
        return f;
    }

    private static void MoveTo(LevelWorld world, Fighter f, Vector3 at) =>
        f.Controller.Push(new Vector2(at.X - f.Position.X, at.Z - f.Position.Z), world.Combat.Level);

    [Fact]
    public void A_rotated_box_fires_entry_and_inside_on_the_way_in_inside_every_tick_and_exit_on_the_way_out()
    {
        // Turned 90° about Y: the box's x runs along −z and its z along +x: it covers x 0…10, z 30…50.
        var (world, log) = World(0, Volume(1, "turned", corner: new Vector3(0, 0, 50), size: new Vector3(20, 30, 10),
            rotation: new Vector3(0, 90, 0)));
        var dummy = Dummy(world, "dummy", new Vector3(15, 0, 40));
        var volume = world.System<TriggerVolumes>().Find("turned")!;
        Assert.False(volume.Contains(dummy));
        Assert.Equal(new Vector3(5, 15, 40), Vector3.Transform(new Vector3(0.5f), volume.BoxToWorld), new Vector3Comparer());
        world.Step();
        Assert.Empty(log);

        MoveTo(world, dummy, new Vector3(5, 0, 40));
        world.Step();
        world.Step();
        MoveTo(world, dummy, new Vector3(5, 0, 60));
        world.Step();
        world.Step();
        Assert.Equal(new[] { "enter", "dummy", "stay", "dummy", "stay", "dummy", "out", "dummy" }, log);
        Assert.Empty(world.System<TriggerVolumes>().VolumesOf(dummy));
    }

    private sealed class Vector3Comparer : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-3f;
        public int GetHashCode(Vector3 v) => 0;
    }

    [Fact]
    public void Once_flags_fire_once_and_a_character_spawned_inside_enters_on_the_next_pass()
    {
        var (world, log) = World(0, Volume(1, "once", F.EntryOnce | F.ExitOnce));
        var a = Dummy(world, "a", new Vector3(10, 0, 40));
        world.Step();
        MoveTo(world, a, new Vector3(10, 0, 0));
        world.Step();
        MoveTo(world, a, new Vector3(10, 0, 40));
        world.Step();
        MoveTo(world, a, new Vector3(10, 0, 0));
        world.Step();
        Assert.Equal(new[] { "enter", "a", "stay", "a", "out", "a", "stay", "a" }, log);
        Assert.Equal(F.EntryOnce | F.ExitOnce | F.EntryDisabled | F.ExitDisabled, world.System<TriggerVolumes>().Find(1)!.Flags);
    }

    [Fact]
    public void Reenabling_a_volume_while_inside_fires_entry_again()
    {
        // Review Focus 1: the entry function still sleeps when it fires again; both runs go on independently.
        var (world, log) = World(30, Volume(1, "room", inside: ""));
        Dummy(world, "a", new Vector3(10, 0, 40));
        world.Step();
        for (int i = 0; i < 10; i++) world.Step();
        world.Scripts.Execute("trigvolume_enable room 0");
        Assert.Empty(world.System<TriggerVolumes>().VolumesOf(world.Combat.Fighters[1]));   // disabling forgets
        world.Step();
        world.Scripts.Execute("trigvolume_enable(\"room\", 1, \"all\")");
        world.Step();
        Assert.Equal(new[] { "enter", "a", "enter", "a" }, log);
        Assert.Equal(2, world.Scripts.Tasks.Count(t => t.Function == "enter"));
        for (int i = 0; i < 40; i++) world.Step();
        Assert.Equal(new[] { "enter", "a", "enter", "a", "woke", "woke" }, log);
    }

    [Fact]
    public void Reset_restores_the_authored_flags_and_functions_and_keeps_the_memory()
    {
        var (world, log) = World(0, Volume(1, "room", F.EntryOnce, inside: ""));
        var a = Dummy(world, "a", new Vector3(10, 0, 40));
        world.Step();
        world.Scripts.Execute("trigvolume_setscript room bare entry");
        world.Scripts.Execute("trigvolume_enable room 0 exit");
        var room = world.System<TriggerVolumes>().Find("room")!;
        Assert.Equal(("bare", F.EntryOnce | F.EntryDisabled | F.ExitDisabled), (room.Entry, room.Flags));
        world.Scripts.Execute("trigvolume_reset room");
        Assert.Equal(("enter", F.EntryOnce), (room.Entry, room.Flags));
        world.Step();
        Assert.Equal(new[] { "enter", "a" }, log);   // still remembered inside: no second entry
        MoveTo(world, a, new Vector3(10, 0, 0));
        world.Step();
        MoveTo(world, a, new Vector3(10, 0, 40));
        world.Step();
        Assert.Equal(new[] { "enter", "a", "out", "a", "enter", "a" }, log);
    }

    [Fact]
    public void Player_only_team_masks_and_a_child_using_its_parents_mask_and_functions()
    {
        var (world, log) = World(0,
            Volume(1, "player", F.PlayerOnly, corner: new Vector3(-10, 0, -10), inside: "", exit: ""),
            Volume(2, "konoko", mask: 0xFFFFFF01, corner: new Vector3(100, 0, 0), inside: "", exit: ""),
            Volume(3, "child", parent: 2, corner: new Vector3(200, 0, 0), entry: "child", inside: "", exit: ""),
            Volume(4, "bare", corner: new Vector3(300, 0, 0), entry: "bare", inside: "", exit: ""));
        Dummy(world, "near", new Vector3(5, 0, 0));          // in "player" with Konoko, not the player
        Dummy(world, "thug", new Vector3(110, 0, 10));       // Syndicate: not in the mask
        Dummy(world, "cop", new Vector3(210, 0, 10), Teams.Konoko);   // the child: its parent's mask admits Konoko
        Dummy(world, "c", new Vector3(310, 0, 10));          // a void function runs without the name
        world.Step();
        Assert.Equal(new[] { "enter", "konoko", "child", "cop", "enter", "cop", "bare" }, log);
    }

    [Fact]
    public void A_player_placed_as_RogueKonoko_is_admitted_by_a_RogueKonoko_only_volume()
    {
        // B1: level 11's Cut_outro, 13's room2_copy, 14's Setup_Final admit only team RogueKonoko (mask 0x20).
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void enter(string who) { dprint(\"enter\"); dprint(who); }" },
            placements: new[] { LevelWorlds.Player() with { Team = CharacterTeam.RogueKonoko } },
            objects: LevelWorlds.Objects(volumes: new[]
            {
                Volume(1, "rogue", mask: 1u << Teams.RogueKonoko, corner: new Vector3(-10, 0, -10), inside: "", exit: ""),
            })));
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        world.Start();
        world.Step();
        Assert.Equal(new[] { "enter", "konoko" }, log);
    }

    [Fact]
    public void Count_takes_the_living_inside_by_the_mask_and_ignores_disabled_and_player_only()
    {
        var (world, log) = World(0, Volume(80, "count", F.Disabled | F.PlayerOnly, mask: 1u << Teams.Syndicate));
        Dummy(world, "a", new Vector3(5, 0, 40));
        Dummy(world, "b", new Vector3(15, 0, 40));
        Dummy(world, "cop", new Vector3(10, 0, 35), Teams.TCTF);
        Dummy(world, "dead", new Vector3(10, 0, 45)).SetHealth(0);
        world.Step();
        Assert.Equal(2, world.System<TriggerVolumes>().Count(80));
        world.Scripts.Execute("if (trigvolume_count(80) eq 2) dprint(\"two\");");
        Assert.Equal(new[] { "two" }, log);   // and nothing fired: the volume is disabled
    }

    [Fact]
    public void A_missing_volume_is_one_allow_listed_warning_per_name()
    {
        var (world, _) = World(0, Volume(1, "febtober2"));
        int before = world.Log.Diagnostics.Count;
        world.Scripts.Execute("trigvolume_enable feb_tober2 0");
        world.Scripts.Execute("trigvolume_reset feb_tober2");
        world.Scripts.Execute("trigvolume_count 99");
        Assert.Equal((0, 2, 1), (world.Log.Errors, world.Log.MissingObjects["trigger volume feb_tober2"], world.Log.MissingObjects["trigger volume 99"]));
        Assert.Equal(before + 2, world.Log.Diagnostics.Count);
    }

    [Fact]
    public void A_deleted_character_is_forgotten_without_an_exit_and_trigger_fires_a_function_by_hand()
    {
        var (world, log) = World(0, Volume(1, "room", inside: ""));
        var a = Dummy(world, "a", new Vector3(10, 0, 40));
        world.Step();
        var volumes = world.System<TriggerVolumes>();
        world.Combat.Remove(a);
        volumes.Forget(a);
        world.Step();
        world.Scripts.Execute("trigvolume_trigger room exit");
        world.Scripts.Execute("trigvolume_trigger room entry a");
        Assert.Equal(new[] { "enter", "a", "out", "konoko" }, log);   // "a" left the world: a missing character
        Assert.Equal(1, world.Log.MissingObjects["character a"]);

        world.Scripts.Execute("trigvolume_kill 1");   // nobody inside but the player, who is never deleted
        Assert.Single(world.Combat.Fighters);
    }

    [Fact]
    public void A_character_remembers_at_most_four_volumes()
    {
        var volumes = Enumerable.Range(1, 5).Select(i => Volume(i, $"v{i}", inside: "", exit: "", entry: "enter")).ToArray();
        var (world, log) = World(0, volumes);
        Dummy(world, "a", new Vector3(10, 0, 40));
        world.Step();
        Assert.Equal(4, log.Count(l => l == "enter"));
        Assert.Equal(4, world.System<TriggerVolumes>().VolumesOf(world.Combat.Fighters[1]).Count);
    }
}
