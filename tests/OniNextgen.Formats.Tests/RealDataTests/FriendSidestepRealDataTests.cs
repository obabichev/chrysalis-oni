using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// A friend in the line for 2 s (ai.md §4.1): on the real classes, whose sidesteps start differently from Konoko's
/// (R-SideStart), the gunman must really get across the line, and then fire.
/// </summary>
public class FriendSidestepRealDataTests(ITestOutputHelper output)
{
    private const int Lasting = 100_000;

    /// <summary>The placed gunman <paramref name="p"/> attacking Konoko from 150 units on <paramref name="floor"/>, an idle friend of its team half way.</summary>
    private static (LevelWorld World, Fighter Gunman, ScriptedBrain Brain, Fighter Friend) Blocked(LevelData level, CharacterPlacement p, BoxCollisionWorld floor)
    {
        var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
        world.Start();
        var her = world.Player!;
        her.SetHealth(Lasting);
        her.Unstoppable = true;
        Assert.True(world.Scripts.Execute($"ai2_spawn {p.Name}").Ok);
        var c = world.Characters.Find(BslValue.Of(p.Name))!;
        var gunman = c.Fighter;
        gunman.SetHealth(Lasting);
        her.Controller.Teleport(Vector3.Zero);
        gunman.Controller.Teleport(new Vector3(0, 0, 150));
        gunman.Controller.SetFacing(MathF.PI);
        var friend = world.Combat.Spawn(gunman.Setup, new Vector3(0, 0, 75), MathF.PI, IdleBrain.Instance, gunman.Team, health: Lasting);
        world.Scripts.Execute($"ai2_attack {p.Name} 0");
        // The test's floor stands in for the level; its real navigation grids say nothing about it.
        var brain = (ScriptedBrain)c.Brain!;
        brain.Melee.Ground = new MeleeGround(floor, null);
        return (world, gunman, brain, friend);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_striker_with_a_rifle_blocked_by_a_friend_moves_across_and_fires()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 6, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var p = level.Placements.First(x => x.Name == "hangar1f_enemy_3");
            var (world, gunman, brain, _) = Blocked(level, p, BoxCollisionWorld.Flat(0));
            for (int t = 0; t < ScriptedBrain.FriendSidestepAfter - 10; t++) world.Step();
            Assert.Equal(0, gunman.Position.X, 1);
            Assert.Equal(0, brain.ShotsFired);
            int ticks = 0;
            float widest = 0;
            for (; ticks < ScriptedBrain.FriendSidestepTicks * 6 && brain.ShotsFired == 0; ticks++)
            {
                world.Step();
                widest = MathF.Max(widest, MathF.Abs(gunman.Position.X));
            }
            output.WriteLine($"{set}: {p.ClassName} {p.Weapon}: fired after +{ticks}, {widest:0.0} units across");
            Assert.True(widest > 4, $"{set}: moved only {widest} across");
            Assert.Equal(MathF.PI, MathF.Abs(gunman.Facing), 0);   // still facing her: a sidestep, not a run
            Assert.True(brain.ShotsFired > 0, $"{set}: never fired, {brain.Activity}");
        }
    }

    /// <summary>Each class placed with a gun in the story levels, one pistol and one rifle each: it fires, or it moved trying.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_gun_class_of_the_story_levels_gets_a_shot_or_moves()
    {
        var stuck = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var seen = new HashSet<string>();
            int classes = 0;
            foreach (int n in new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18, 19 })
            {
                using var level = LevelDataLoader.Load(data, n, armory, new LevelDataOptions(Scripts: false));
                foreach (var p in level.Placements.Where(x => x.Weapon is not ("" or "none") && (x.Flags & CharacterFlags.IsPlayer) == 0))
                {
                    if (armory.Find(p.Weapon) is not { } weapon || !seen.Add($"{p.ClassName} {weapon.IsRifle}")) continue;
                    classes++;
                    var (world, gunman, brain, _) = Blocked(level, p, BoxCollisionWorld.Flat(0));
                    var start = gunman.Position;
                    float farthest = 0;
                    for (int t = 0; t < 600 && brain.ShotsFired == 0; t++)
                    {
                        world.Step();
                        farthest = MathF.Max(farthest, Vector3.Distance(gunman.Position, start));
                    }
                    // A firing charge goes by a route and never reaches the sidestep; off the level's grids here it has none.
                    if (brain.ShotsFired == 0 && farthest < 2 && !brain.Activity.StartsWith("charge")) stuck.Add($"{set} level {n} {p.Name} {p.ClassName} {p.Weapon}: {brain.Activity} at {gunman.Position}");
                    if (brain.ShotsFired == 0) output.WriteLine($"{set} level {n} {p.Name} {p.ClassName} {p.Weapon}: no shot, {farthest:0.0} moved, {brain.Activity}");
                }
            }
            output.WriteLine($"{set}: {classes} class and gun kinds");
            Assert.True(classes > 40, $"{set}: only {classes}");
        }
        Assert.Empty(stuck);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_real_gunman_stepping_aside_stays_on_a_catwalk()
    {
        // A sidestep carries on after its release, up to 18 units (a ninja's), so the edge must be seen that far off, and the
        // other way is only open after a stop. Half widths from no room to step, past that carry, to room to step.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (var (number, name) in new[] { (6, "hangar1f_enemy_3"), (12, "C_N18"), (2, "patrol_striker_2"), (2, "low_thug_2") })
            {
                using var level = LevelDataLoader.Load(data, number, armory, new LevelDataOptions(Scripts: false));
                var p = level.Placements.First(x => x.Name == name);
                foreach (float half in new[] { 6f, 8f, 10f, 12f, 14f, 16f, 18f, 20f, 22f, 24f, 28f, 40f })
                {
                    var boxes = new BoxCollisionWorld().Add(new Vector3(-400, -50, -400), new Vector3(400, -40, 400))
                        .Add(new Vector3(-half, -10, -400), new Vector3(half, 0, 400));
                    var (world, gunman, _, _) = Blocked(level, p, boxes);
                    float widest = 0;
                    for (int t = 0; t < ScriptedBrain.FriendSidestepAfter * 6; t++)
                    {
                        world.Step();
                        widest = MathF.Max(widest, MathF.Abs(gunman.Position.X));
                        Assert.True(gunman.Position.Y > -1, $"{set} {name}: {half} wide: fell at tick {t}, {gunman.Position}");
                    }
                    output.WriteLine($"{set} {name} half {half}: {widest:0.0} across");
                    if (half == 40) Assert.True(widest > 2, $"{set} {name}: moved only {widest} across");
                }
            }
        }
    }
}
