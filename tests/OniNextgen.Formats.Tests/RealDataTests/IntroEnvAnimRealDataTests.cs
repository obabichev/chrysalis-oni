using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Play-through 5, level 14: "at the start of level 14, in the intro cutscene, Konoko's head sticks through the wall".
/// The intro drives her body with environment animations (<c>IntroKonBox01</c>–<c>04</c>, norotation) paired with
/// RealWorld animations (<c>KONOKOlev14_IntroJump</c>, <c>IntroHide</c>, <c>IntroRun</c>, <c>IntroDive</c>): the box
/// holds her pelvis, the animation her pose. The start room's turrets (ids 1 and 4) shot her through the cutscene: a hit
/// reaction or knockdown then replaced the scripted animation while the box still held her pelvis, so a falling or lying
/// pose hung at the hiding place and at the door, through the panel and the floor (measured: knocked down in the dive's
/// box at frame 180, and on the ledge before the jump). R-TurretCutscene keeps them from firing.
/// </summary>
public class IntroEnvAnimRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_14s_intro_boxes_drive_only_the_scripted_animations_and_nothing_hurts_her()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 14, Armory.Load(data));
            var floor = new BoxCollisionWorld()
                .Add(new Vector3(-40, 130, -458), new Vector3(15, 138.97287f, -440))
                .Add(new Vector3(-3000, 60, -3000), new Vector3(3000, 72, 3000));
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
            world.Start();
            var her = world.Player!;
            for (int i = 0; i < 100 && !world.Cutscene.InCutscene; i++) world.Step();
            int health = her.Health;
            var driven = new SortedSet<string>();
            var reactions = new List<string>();
            for (int i = 0; i < 4000 && world.Cutscene.InCutscene; i++)
            {
                world.Step();
                var a = her.Controller.Animation;
                bool reaction = Reactions.IsKnockdown(a.Type) || a.Type.ToString().StartsWith("Hit", StringComparison.Ordinal)
                    || Reactions.StanceOf(her.Controller) == Stance.Fallen;
                if (world.Overrides.Find(her)?.EnvAnim is { } box)
                {
                    driven.Add($"{box.Animation.Name}+{a.ShortName}");
                    if (reaction) reactions.Add($"tick {world.Tick} {box.Animation.Name}@{box.Frame} {a.ShortName}");
                }
                else if (reaction) reactions.Add($"tick {world.Tick} {a.ShortName}");
            }
            output.WriteLine($"{set}: {string.Join(", ", driven)}; health {health} -> {her.Health}; reactions: {string.Join("; ", reactions.Take(5))}");
            Assert.False(world.Cutscene.InCutscene);
            Assert.Empty(reactions);
            Assert.Equal(health, her.Health);
            foreach (var pair in new[] { "IntroKonBox01+KONOKOlev14_IntroJump", "IntroKonBox02+KONOKOlev14_IntroHide",
                         "IntroKonBox03+KONOKOlev14_IntroRun", "IntroKonBox04+KONOKOlev14_IntroDive" })
                Assert.Contains(pair, driven);
        }
    }
}
