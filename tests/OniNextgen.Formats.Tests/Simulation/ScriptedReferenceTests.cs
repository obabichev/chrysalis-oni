using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Review Focus 4: a character the scripts refer to leaves the world in the middle of something.</summary>
public class ScriptedReferenceTests
{
    /// <summary>
    /// <c>thug</c> (TCTF) and <c>guard</c> (Syndicate, forced onto the thug) are spawned; the thug plays a walk film and
    /// a scripted animation inside the volume <c>room</c>, the camera follows it, and a forked task waits for it to punch.
    /// </summary>
    private static (LevelWorld World, List<string> Log) World()
    {
        var thug = SpawnTests.Placement(2, "thug", team: CharacterTeam.TCTF);
        var guard = SpawnTests.Placement(3, "guard", x: 300);
        var room = TriggerVolumeTests.Volume(1, "room", corner: new Vector3(-20, 0, 30), size: new Vector3(40, 30, 200));
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\nai2_spawn thug\nai2_spawn guard\nai2_attack guard thug\nchr_focus 1\n" +
            "playback thug walk fromhere\nchr_animate thug KONOKOturn_right 600\nfork waiter\n}",
            "func void waiter(void) { chr_wait_animtype thug Punch\ndprint(\"wait over\"); }",
            "func void enter(string who) { dprint(\"enter\"); }",
            "func void stay(string who) { }",
            "func void out(string who) { dprint(\"out\"); }",
            "func void spawned(string who) { }",
            "func void died(string who) { }",
        }, placements: new[] { LevelWorlds.Player(), thug, guard },
            objects: LevelWorlds.Objects(volumes: new[] { room }, films: new[] { FilmPlayerTests.Walk(frames: 600) })));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    [Fact]
    public void A_character_leaving_the_world_ends_every_wait_film_and_reference_on_it()
    {
        var (world, log) = World();
        var thug = world.Characters.Find(BslValue.Of("thug"))!;
        var guard = (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain;
        world.Step();
        world.Step();
        Assert.Equal(new[] { "enter 0" }, log);
        Assert.True(world.Overrides.FilmPlaying(thug.Fighter));
        Assert.True(thug.Fighter.Controller.ScriptLocked);
        Assert.Single(world.System<TriggerVolumes>().VolumesOf(thug.Fighter));
        Assert.Equal(thug.Fighter, guard.ForcedTarget);
        Assert.Equal(thug.Fighter, world.CameraStar);
        Assert.Single(world.Scripts.Tasks);

        Assert.True(world.Scripts.Execute("chr_delete thug").Ok);
        world.Step();
        Assert.Equal(new[] { "enter 0", $"wait over {world.Tick - 1}" }, log);   // the wait ends; no exit call for a deleted one
        Assert.Empty(world.Scripts.Tasks);
        Assert.Null(thug.Fighter.Driver);
        Assert.False(world.Overrides.FilmPlaying(thug.Fighter));
        Assert.DoesNotContain(thug.Fighter, world.Combat.Fighters);
        Assert.Empty(world.System<TriggerVolumes>().VolumesOf(thug.Fighter));
        Assert.Null(guard.ForcedTarget);
        Assert.Equal(world.Player, world.CameraStar);
        Assert.Null(world.Characters.Find(BslValue.Of("thug"), includeDead: true));

        Assert.True(world.Scripts.Execute("ai2_spawn thug force").Ok);
        var again = world.Characters.Find(BslValue.Of("thug"))!;
        Assert.NotSame(thug.Fighter, again.Fighter);
        Assert.False(world.Overrides.FilmPlaying(again.Fighter));
        Assert.False(again.Fighter.Controller.ScriptLocked);
        world.Step();
        Assert.Null(guard.ForcedTarget);
        Assert.Equal(0, world.Log.Errors);
    }
}
