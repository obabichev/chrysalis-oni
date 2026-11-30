using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Challenge levels on the player's own data (challenge spec §5): both data sets.</summary>
public class ChallengeRealDataTests
{
    // Vanilla keeps these classes in levels 1, 2, 12 and 6; AE all in level0.
    internal const string Spread = """
        name spread
        number 90
        host 1
        floor at=0,-1,0 size=20,1,20 tex=WH_CONCRETE_256 uv=0.25
        box at=4,0,4 size=1.5,1.5,1.5 tex=CRATE_A1
        spawn north at=0,0,-8
        player_start at=0,0,8 facing=180
        wave 1
          spawn a class=thug_wh_1 at=north
          spawn b class=muro_generic at=north
          spawn c class=ninja_med_1 at=north
          spawn d class=sniper_generic at=north weapon=w8_mbo
        """;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_challenge_loads_classes_from_every_file_that_holds_them()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var level = ChallengeParser.Parse(Spread, "spread.level");
            var log = new List<string>();
            using var levelData = ChallengeDataLoader.Load(data, level, Armory.Load(data), log.Add);
            foreach (string name in new[] { "konoko_generic", "thug_wh_1", "muro_generic", "ninja_med_1", "sniper_generic" })
                Assert.True(levelData.Classes.ContainsKey(name) && levelData.Setups.ContainsKey(name), $"{set}: {name}");
            Assert.NotNull(levelData.Player);
            Assert.DoesNotContain(levelData.Level.Textures, t => t is null || ReferenceEquals(t, ChallengeRoomBuilder.Neutral));
            Assert.NotEmpty(levelData.MeleeProfiles);
            Assert.NotEmpty(levelData.CombatProfiles);
            Assert.NotNull(levelData.Particles);
            Assert.Single(levelData.Level.Navigation.Rooms);
            Assert.Contains("thug_wh_1", levelData.GameSounds.Classes.Keys);
            Assert.DoesNotContain(log, l => l.Contains("stands in"));
            int files = CharacterCatalog.List(data).Where(e => levelData.Classes.ContainsKey(e.Name)).Select(e => e.Level).Distinct().Count();
            Assert.True(set == "ae" ? files == 1 : files >= 4, $"{set}: classes from {files} files");
        }
    }

    private const string SmallArena = """
        name small
        number 90
        floor at=0,-1,0 size=20,1,20 tex=WH_CONCRETE_256 uv=0.25
        box at=-3,0,0 size=1.5,1.5,1.5 tex=CRATE_A1
        light ambient color=0.5,0.5,0.5
        spawn north at=0,0,-8
        player_start at=0,0,6 facing=180
        wave 1
          spawn worker class=thug_wh_1 at=north
        """;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Wave_one_of_a_small_arena_comes_to_her_in_both_sets()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var level = ChallengeParser.Parse(SmallArena, "small.level");
            using var levelData = ChallengeDataLoader.Load(data, level, Armory.Load(data), _ => { });
            var box = ChallengeRoomBuilder.BoxWorld(levelData.Challenge!);
            var world = new LevelWorld(levelData, box, box, new LevelWorldOptions { Scripts = false });
            world.Start();
            world.Player!.Invincible = true;
            var d = world.Challenge!;
            bool engaged = false;
            while (world.Tick < ChallengeDirector.StartTicks + 1200 && !engaged)
            {
                world.Step();
                engaged = d.Enemies.Any(e => e.Character is { Fighter: { Alive: true } f } && d.Engaged(f, world.Player!));
            }
            Assert.True(engaged, $"{set}: the worker never came within {ChallengeDirector.ReachDistance} units of her by tick {world.Tick}");
            Assert.Equal(0, d.Respawns);
        }
    }
}
