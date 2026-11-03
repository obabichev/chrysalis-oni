using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Level 19's <c>unlock44</c> (level-completion.md B3): it turns her input off and spawns <c>C_Er79</c>, whose patrol
/// <c>patrol_79</c> calls the scripts that open door 44 and turn input back on. The level's intro ends with
/// <c>ai2_allpassive 1</c> just before <c>end_cutscene</c>; the elite stood passive at point 0 while the two were separate
/// switches. On a flat floor at the elite's height.
/// </summary>
public class CompoundPatrolRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Unlock44s_elite_walks_patrol_79_and_its_scripts_turn_her_input_back_on()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 19, Armory.Load(data));
            var floor = BoxCollisionWorld.Flat(45);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
            world.Start();
            // On the flat floor no wall hides her from the level's turrets (id 1), whose gunfire would call the elite off his patrol.
            world.Scripts.Execute("turret_deactivate 1");
            // The intro: its cutscene ends with ai2_allpassive 1 just before end_cutscene.
            for (int i = 0; i < 6000 && (world.Tick < 60 || world.Cutscene.InCutscene || !world.InputLock.InputEnabled); i++) world.Step();
            Assert.False(world.Cutscene.InCutscene);
            world.Scripts.Execute("unlock44 none");
            var elite = world.Characters.Find(OniNextgen.Scripting.BslValue.Of("C_Er79"))!;
            var brain = Assert.IsType<ScriptedBrain>(elite.Brain);
            Assert.False(world.InputLock.InputEnabled);
            for (int i = 0; i < 1800; i++)
            {
                world.Step();
                if (world.InputLock.InputEnabled) break;
            }
            output.WriteLine($"{set}: tick {world.Tick}, input {(world.InputLock.InputEnabled ? "on" : "off")}; the elite at point {brain.Current?.Index} of {brain.Current?.Path.Name}");
            Assert.True(world.InputLock.InputEnabled, $"{set}: point {brain.Current?.Index}, {brain.Activity}");
            Assert.Equal(0, world.Log.Errors);
        }
    }
}
