using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// R-VoidFall (movement.md §5.5) on the real levels: whoever falls out of the level, past its AKEV bounding box, dies
/// (the player through the death flow, once), a body is retired, and a deep fall onto a floor inside the level still
/// lands with its fall damage. The worlds are box worlds: the level's data, an empty or a wide floor for collision.
/// </summary>
public class VoidFallRealDataTests(ITestOutputHelper output)
{
    private const int Budget = 900;

    private static LevelWorld Open(LevelData data, BoxCollisionWorld floor)
    {
        var world = new LevelWorld(data, floor, floor,
            new LevelWorldOptions { AutoDismissModals = true, ScriptSavePoints = true, Checkpoints = new MemoryCheckpointStore() });
        world.Start();
        return world;
    }

    /// <summary>Steps through the level's opening until the player has her control (cutscenes and locked input spare her).</summary>
    private static void HandControlBack(LevelWorld world)
    {
        for (int i = 0; i < 700; i++) world.Step();
        for (int i = 0; i < 3000 && world.Player!.Spared?.Invoke() == true; i++) world.Step();
        Assert.True(world.Player!.Spared?.Invoke() != true, "the player never got control");
    }

    private static int DiedCount(LevelWorld world, Fighter f) =>
        world.Combat.CharacterEvents.Count(e => e.Fighter == f && e.Kind == CharacterEventKind.Died);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_player_with_no_floor_dies_once_and_loses_the_level()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int number in new[] { 1 })   // level 2 keeps her input locked for good without the player's actions
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                Assert.NotEqual(level.Level.BoundsMin, level.Level.BoundsMax);
                var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = Open(level, floor);
                HandControlBack(world);
                Assert.Equal(LevelOutcome.Playing, world.Outcome);
                floor.Boxes.Clear();   // the floor under her goes: nothing to stand on
                var player = world.Player!;
                int died = 0, start = world.Tick;
                Assert.True(player.Alive);
                for (int i = 0; i < Budget && world.Outcome == LevelOutcome.Playing; i++)
                {
                    world.Step();
                    died += DiedCount(world, player);
                }
                Assert.False(player.Alive);
                Assert.Equal(1, died);
                Assert.Equal(LevelOutcome.Lost, world.Outcome);
                Assert.True(player.Position.Y > -1000, $"{set} L{number}: stopped at {player.Position.Y}");
                Assert.Equal(0, world.Log.Errors);
                output.WriteLine($"{set} L{number}: lost {world.Tick - start} ticks after the floor went, at y={player.Position.Y} (void under {world.Lifecycle.VoidY})");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void An_invincible_player_with_no_floor_is_held_at_the_line_alive()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = Open(level, floor);
            HandControlBack(world);
            floor.Boxes.Clear();
            var player = world.Player!;
            player.Invincible = true;
            for (int i = 0; i < 400; i++) world.Step();
            Assert.True(player.Alive);
            Assert.InRange(player.Position.Y, world.Lifecycle.VoidY!.Value - 10, world.Lifecycle.VoidY.Value + 1);
            Assert.Equal(LevelOutcome.Playing, world.Outcome);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_character_and_then_its_body_fall_out_of_the_level_and_are_retired()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            // The player stands on a floor; the other character is put over the side, where there is none.
            var floor = new BoxCollisionWorld().Add(new Vector3(-50, -10, -50), new Vector3(50, 0, 50));
            var world = Open(level, floor);
            world.Player!.Controller.Teleport(new Vector3(0, 0, 0));
            var setup = level.Setups.Values.First(s => s != world.Player.Setup);
            var other = world.Combat.Spawn(setup, new Vector3(500, 0, 500), 0, IdleBrain.Instance, Teams.Syndicate, null, null);
            int died = 0;
            for (int i = 0; i < Budget && other.Alive; i++)
            {
                world.Step();
                died += DiedCount(world, other);
            }
            Assert.False(other.Alive);
            Assert.Equal(1, died);
            for (int i = 0; i < 5; i++) world.Step();
            Assert.DoesNotContain(other, world.Combat.Fighters);   // retired, not falling on
            Assert.True(world.Player.Alive);
            Assert.Equal(LevelOutcome.Playing, world.Outcome);
            output.WriteLine($"{set}: died at tick {world.Tick}, retired");
        }
    }

    /// <summary>
    /// An unkillable character (a boss: level 12's OutroNinja) out of the level is defeated, not killed: the original's
    /// long fall is ordinary damage of all its health [L], which an unkillable one survives with 1 and its defeated script
    /// runs. It used to die with no defeated script, so level 12's outro never fired.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void An_unkillable_character_out_of_the_level_is_defeated_and_held_at_the_line()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            var floor = new BoxCollisionWorld().Add(new Vector3(-50, -10, -50), new Vector3(50, 0, 50));
            var world = Open(level, floor);
            world.Player!.Controller.Teleport(new Vector3(0, 0, 0));
            var setup = level.Setups.Values.First(s => s != world.Player.Setup);
            var boss = world.Combat.Spawn(setup, new Vector3(500, 0, 500), 0, IdleBrain.Instance, Teams.Syndicate, null, null);
            boss.Unkillable = true;
            int defeated = 0, died = 0;
            for (int i = 0; i < Budget; i++)
            {
                world.Step();
                defeated += world.Combat.CharacterEvents.Count(e => e.Fighter == boss && e.Kind == CharacterEventKind.Defeated);
                died += DiedCount(world, boss);
            }
            Assert.True(boss.Alive);
            Assert.Equal(1, boss.Health);
            Assert.Equal(1, defeated);
            Assert.Equal(0, died);
            Assert.Contains(boss, world.Combat.Fighters);
            Assert.InRange(boss.Position.Y, world.Lifecycle.VoidY!.Value - 10, world.Lifecycle.VoidY.Value + 1);
            output.WriteLine($"{set}: defeated, held at y={boss.Position.Y}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_dead_body_with_no_floor_is_retired()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            var floor = new BoxCollisionWorld().Add(new Vector3(-50, -10, -50), new Vector3(50, 0, 50));
            var world = Open(level, floor);
            world.Player!.Controller.Teleport(new Vector3(0, 0, 0));
            var setup = level.Setups.Values.First(s => s != world.Player.Setup);
            var body = world.Combat.Spawn(setup, new Vector3(500, 0, 500), 0, IdleBrain.Instance, Teams.Syndicate, null, null);
            body.Controller.Teleport(new Vector3(500, 0, 500));
            body.SetHealth(0);   // dead before it falls: only the retiring can end its fall
            int i = 0;
            for (; i < Budget && world.Combat.Fighters.Contains(body); i++) world.Step();
            Assert.DoesNotContain(body, world.Combat.Fighters);
            Assert.True(body.Position.Y < world.Lifecycle.VoidY + 1);
            output.WriteLine($"{set}: body retired after {i} ticks at y={body.Position.Y}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_deep_fall_onto_a_floor_inside_the_level_lands_with_its_damage()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            float bottom = level.Level.BoundsMin.Y;   // the pit's floor is the lowest floor the level has
            var floor = new BoxCollisionWorld().Add(new Vector3(-5000, bottom - 10, -5000), new Vector3(5000, bottom, 5000));
            var world = Open(level, floor);
            var player = world.Player!;
            player.Controller.Teleport(new Vector3(0, bottom + 120, 0));   // 120 up: hurts (45..135), does not kill
            int full = player.Health;
            for (int i = 0; i < 300; i++) world.Step();
            Assert.True(player.Alive);
            Assert.True(player.Controller.OnFloor);
            Assert.InRange(player.Position.Y, bottom - 1, bottom + 1);
            Assert.True(player.Health < full, "the landing took its damage");
            Assert.Equal(LevelOutcome.Playing, world.Outcome);
            output.WriteLine($"{set}: landed at {player.Position.Y}, health {player.Health}/{full}");
        }
    }
}
