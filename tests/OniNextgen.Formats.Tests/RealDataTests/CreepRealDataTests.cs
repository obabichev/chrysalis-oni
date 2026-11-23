using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// R-CreepStill (scripted-characters.md §4): an AI in creep mode holds crouch while it stands. Level 10's intro sets
/// Shinatama with <c>ShinShinSet</c> and then <c>ai2_setmovementmode ShinShin creep</c>; passive, she waits crouched in
/// her corner until her cutscene seats her (play-through 3: she stood).
/// </summary>
public class CreepRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_10s_shinatama_waits_crouched_after_the_intro()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 10, Armory.Load(data));
            var floor = BoxCollisionWorld.Flat(0, 20000);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true, Combat = new CombatSettings { FallDamage = false } });
            world.Start();
            var shin = world.Characters.Find(BslValue.Of("ShinShin"))!.Fighter;
            for (int i = 0; i < 700; i++) world.Step();   // the intro's film at 544, creep 90 ticks later
            for (int i = 0; i < 120; i++) world.Step();
            var group = CharacterController.Group(shin.Controller.State);
            output.WriteLine($"{set}: tick {world.Tick}, Shinatama {shin.Controller.State} ({group}), {shin.Controller.Animation.Name}");
            Assert.Equal(CharacterController.StateGroup.Crouched, group);
        }
    }
}
