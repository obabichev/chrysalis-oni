using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Level 18's ending (<c>tctf_ii_cutscene.bsl</c> <c>Zom</c>, both sets): Konoko drops her pistol (film ZomKonokoDrop), comes up
/// behind Griffin and, as he turns (ZomGriffinTurn), throws him with forward + kick pressed three ticks into her first
/// run step (film ZomKonokoThrow, frame 48): the pistol disarm <c>KONPISthrow_fw_k</c> from RunStart, a shortcut that
/// replaces the atomic step. She takes his pistol and holds him down with it; after the cutscene the choice is hers:
/// shoot him (his die function <c>grifdies</c>: <c>killed_griffen 1</c>, OutroKill) or walk away (volume 35, OutroNoKill).
/// Play-through 6: the press was dropped as too early (R-PressWindow), the throw never came, Griffin kept his pistol.
/// </summary>
public class GriffinEndingRealDataTests(ITestOutputHelper output)
{
    /// <summary>The cutscene's films all stand on the floor of Griffin's room (y −90): a flat floor there.</summary>
    private const float RoomFloor = -90;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Her_throw_takes_Griffins_pistol_and_she_can_shoot_him()
    {
        foreach (var (set, folder) in RealData.DataSets()) Ending(set, folder);
    }

    private void Ending(string set, string folder)
    {
        using var data = GameData.Open(folder);
        using var level = LevelDataLoader.Load(data, 18, Armory.Load(data));
        var floor = BoxCollisionWorld.Flat(RoomFloor);
        var flags = new MemoryCheckpointStore();
        var world = new LevelWorld(level, floor, floor, new LevelWorldOptions
        {
            SavePoint = 5, AutoDismissModals = true, StoryFlags = flags, Combat = new CombatSettings { FallDamage = false },
        });
        world.Start();
        for (int i = 0; i < 200; i++) world.Step();
        var her = world.Player!;
        var griffin = world.Characters.Find(BslValue.Of("ZomGrif"))!.Fighter;
        Assert.NotNull(griffin.Weapon);
        // outta_sight's last lines (its zombie-particle sleeps left out).
        Assert.True(world.Scripts.Execute("ai2_makeignoreplayer ZomGrif 0").Ok);
        Assert.True(world.Scripts.Execute("Zom").Ok);
        bool thrown = false;
        int ticks = 0;
        for (; ticks < 5000 && (ticks < 100 || world.Cutscene.InCutscene); ticks++)
        {
            world.Step();
            thrown |= griffin.ThrownBy == her;
        }
        Assert.False(world.Cutscene.InCutscene);
        output.WriteLine($"{set}: cutscene over after {ticks} ticks: thrown {thrown}, she holds {her.Weapon?.Class.Name ?? "nothing"} (drawn {her.Armed}), he holds {griffin.Weapon?.Class.Name ?? "nothing"}");
        Assert.True(thrown, "ZomKonokoThrow did not throw Griffin");
        Assert.Equal("w1_tap", her.Weapon?.Class.Name);
        Assert.True(her.Armed);
        Assert.Null(griffin.Weapon);

        // He stays unarmed (neutral, every AI passive) while she makes up her mind; then she shoots him.
        for (int i = 0; i < 300; i++) world.Step();
        Assert.Null(griffin.Weapon);
        Assert.True(griffin.Alive);
        int shots = 0;
        for (int t = 0; t < 600 && griffin.Alive; t++)
        {
            var target = griffin.Position + new Vector3(0, 12, 0);
            var to = target - her.Position;
            float yaw = MathF.Atan2(-to.X, -to.Z);
            var eye = her.Position + new Vector3(0, 18, 0) - Vector3.Normalize(new Vector3(to.X, 0, to.Z)) * 25;
            bool fire = t % 20 == 10;
            shots += fire ? 1 : 0;
            world.PlayerBrain.Input = new PlayerInput(0, 0, yaw, Fire: fire, Aim: new AimRay(eye, Vector3.Normalize(target - eye)));
            world.Step();
        }
        world.PlayerBrain.Input = default;
        output.WriteLine($"{set}: after {shots} trigger pulls: Griffin alive {griffin.Alive}");
        Assert.False(griffin.Alive);
        for (int i = 0; i < 1000 && world.Outcome == LevelOutcome.Playing; i++) world.Step();
        Assert.Equal(1, flags.StoryFlag(LevelFlow.GriffinFlag));   // grifdies: killed_griffen 1, then OutroKill
        Assert.Equal(LevelOutcome.Won, world.Outcome);
        Assert.Equal(0, world.Log.Errors);
    }
}
