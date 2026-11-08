using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using static OniNextgen.Formats.Tests.Simulation.TriggerVolumeTests;
using F = OniNextgen.Formats.Templates.TriggerVolumeFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-EndRecheck (ours; level-completion.md §5.7), on level 11's pattern: volume <c>roof</c> (x 0…100, z 0…100) runs
/// <c>check</c> while she is inside: it turns <c>roof</c> off and, when nobody of team Syndicate is in it, turns the end volume
/// <c>exit</c> (x 200…220) on, else it turns <c>roof</c> back on a second later. Volume <c>ambush</c> (x 40…120, across the
/// roof's east part and beyond it, once) spawns the ambusher and turns <c>exit</c> off. Reached before the ambush (nobody on the roof yet), the check
/// turns the end on, then the ambush turns it off for good in the original.
/// </summary>
public class EndRecheckTests
{
    private const string Scripts =
        "func void check(string who)\n{\ntrigvolume_enable roof 0\nif (trigvolume_count(5) eq 0)\n{\ntrigvolume_enable exit 1\n}\n" +
        "if (trigvolume_count(5) ne 0)\n{\nsleep 60\ntrigvolume_enable roof 1\n}\n}\n" +
        "func void ambush(string who)\n{\nai2_spawn thug\ntrigvolume_enable exit 0\n}\n" +
        "func void you_win(string who)\n{\nwin\n}\n" +
        "func void main(void)\n{\ntrigvolume_enable exit 0\n}\n";

    private static LevelWorld World(bool recheck)
    {
        var roof = Volume(1, "roof", F.PlayerOnly, corner: new Vector3(0, 0, 0), size: new Vector3(100, 30, 100), entry: "", inside: "check", exit: "");
        var count = Volume(5, "count", F.None, mask: 1u << Teams.Syndicate, corner: new Vector3(0, 0, 0), size: new Vector3(100, 30, 100), entry: "", inside: "", exit: "");
        var ambush = Volume(2, "ambush", F.PlayerOnly | F.EntryOnce, corner: new Vector3(40, 0, 0), size: new Vector3(80, 30, 100), entry: "ambush", inside: "", exit: "");
        var exit = Volume(3, "exit", F.PlayerOnly, corner: new Vector3(200, 0, 0), size: new Vector3(20, 30, 20), entry: "you_win", inside: "", exit: "");
        var thug = new CharacterPlacement(2, "thug", "thug", "", new Vector3(80, 0, 50), 0, CharacterFlags.NotInitiallyPresent, CharacterTeam.Syndicate);
        var data = LevelWorlds.Data(new[] { Scripts }, placements: new[] { LevelWorlds.Player(), thug },
            objects: LevelWorlds.Objects(volumes: new[] { roof, count, ambush, exit }),
            setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.Konoko, ["thug"] = CombatDriver.Konoko with { Name = "thug" } });
        var world = LevelWorlds.World(data, new LevelWorldOptions { EndRecheck = recheck });
        world.Start();
        return world;
    }

    private static void Put(LevelWorld world, Vector3 at, int ticks)
    {
        world.Player!.Controller.Teleport(at);
        for (int i = 0; i < ticks; i++) world.Step();
    }

    /// <summary>She reaches the roof before the ambush (the check turns the end on), then walks into the ambush, kills the ambusher and goes to the end.</summary>
    private static (LevelWorld World, TriggerVolumes Volumes) EndFirst(bool recheck)
    {
        var world = World(recheck);
        var volumes = world.System<TriggerVolumes>();
        Put(world, new Vector3(20, 0, 50), 10);           // on the roof, west of the ambush: nobody counted
        Assert.True(volumes.Find("exit")!.Enabled);
        Assert.False(volumes.Find("roof")!.Enabled);       // the check turned itself off
        Put(world, new Vector3(50, 0, 50), 10);            // the ambush: the thug comes, the end goes off
        Assert.False(volumes.Find("exit")!.Enabled);
        var thug = world.Characters.Find(OniNextgen.Scripting.BslValue.Of("thug"))!.Fighter;
        Put(world, new Vector3(70, 0, 50), 120);           // on the roof with the thug: the check (if it runs) waits
        Assert.False(volumes.Find("exit")!.Enabled);
        thug.SetHealth(0);
        Put(world, new Vector3(70, 0, 50), 200);           // the thug down
        Put(world, new Vector3(210, 0, 10), 10);           // the end volume
        return (world, volumes);
    }

    [Fact]
    public void In_the_original_the_end_stays_off_once_the_ambush_turned_it_off_after_the_check()
    {
        var (world, volumes) = EndFirst(recheck: false);
        Assert.Equal(LevelOutcome.Playing, world.Outcome);
        Assert.False(volumes.Find("exit")!.Enabled);
        Assert.Equal(0, volumes.EndRechecks);
    }

    [Fact]
    public void Our_rule_turns_the_check_on_again_and_the_level_ends_once_the_ambusher_is_down()
    {
        var (world, volumes) = EndFirst(recheck: true);
        Assert.Equal(1, volumes.EndRechecks);
        Assert.Equal(LevelOutcome.Won, world.Outcome);
    }

    [Fact]
    public void In_the_intended_order_the_rule_does_nothing()
    {
        var world = World(recheck: true);
        var volumes = world.System<TriggerVolumes>();
        Put(world, new Vector3(110, 0, 50), 10);           // the ambush first (its east end, off the roof): the end is off already
        Assert.False(volumes.Find("exit")!.Enabled);
        world.Characters.Find(OniNextgen.Scripting.BslValue.Of("thug"))!.Fighter.SetHealth(0);
        Put(world, new Vector3(70, 0, 50), 200);
        Put(world, new Vector3(210, 0, 10), 10);
        Assert.Equal(0, volumes.EndRechecks);
        Assert.Equal(LevelOutcome.Won, world.Outcome);
    }
}

/// <summary>
/// R-EndRecheck on real level 11 (both sets), on a flat floor at the roof's height: she is on the roof before the ninjas'
/// ambush (the window ninja already gone), so <c>check_outro</c> turns <c>Cut_outro</c> on and its own volume off; then she
/// walks into <c>FaceNinjaSet</c>, whose <c>FaceSet</c> spawns the ninjas and turns <c>Cut_outro</c> off. With our rule the
/// check volume comes back, waits while the ninjas are on the roof and turns the end on again once they are down.
/// </summary>
public class EndRecheckRealDataTests
{
    private static (LevelWorld World, TriggerVolumes Volumes) Run(string folder, bool recheck)
    {
        var data = OniNextgen.Formats.Container.GameData.Open(folder);
        var level = LevelDataLoader.Load(data, 11, Armory.Load(data));
        var floor = BoxCollisionWorld.Flat(75);
        var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true, EndRecheck = recheck });
        world.Start();
        for (int i = 0; i < 6000 && (world.Tick < 60 || world.Cutscene.InCutscene || !world.InputLock.InputEnabled); i++)
        {
            if (world.Cutscene.CanSkip) world.RunSkip(() => true);
            world.Step();
        }
        var volumes = world.System<TriggerVolumes>();
        var her = world.Player!;
        her.Invincible = true;
        void At(float x, float z, int ticks)
        {
            her.Controller.Teleport(new Vector3(x, 76, z));
            for (int i = 0; i < ticks; i++) world.Step();
        }
        // Nobody of the ninjas' team on the roof (the window ninja gone): the check turns the end on.
        foreach (var f in world.Combat.Fighters.Where(f => f != her && volumes.Find("tv_count_ninjas")!.Contains(f)).ToList()) world.Characters.Delete(f);
        At(310, -560, 30);
        Assert.True(volumes.Find("Cut_outro")!.Enabled);
        Assert.False(volumes.Find("tv_check_outro")!.Enabled);
        At(370, -500, 90);   // the ambush: FaceSet spawns the ninjas, then turns the end off
        Assert.False(volumes.Find("Cut_outro")!.Enabled);
        At(420, -560, 130);  // on the roof with the ninjas
        Assert.False(volumes.Find("Cut_outro")!.Enabled);
        foreach (var name in new[] { "FaceNinja", "FaceNinja2", "FaceNinja3" })
            if (world.Characters.Find(OniNextgen.Scripting.BslValue.Of(name)) is { } ninja) world.Characters.Delete(ninja.Fighter);
        At(420, -560, 130);
        return (world, volumes);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_11s_end_comes_back_after_the_ambush_turned_it_off_and_stays_off_in_the_original()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            var (modern, modernVolumes) = Run(folder, recheck: true);
            Assert.True(modernVolumes.Find("Cut_outro")!.Enabled, set);
            Assert.Equal(1, modernVolumes.EndRechecks);
            Assert.Equal(0, modern.Log.Errors);
            var (_, original) = Run(folder, recheck: false);
            Assert.False(original.Find("Cut_outro")!.Enabled, set);
        }
    }
}
