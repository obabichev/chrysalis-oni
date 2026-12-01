using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Challenge rooms and worlds for the unit tests: stick-bodied fighters (<see cref="CombatDriver.Konoko"/> as every class) on the room's own boxes.</summary>
public static class ChallengeWorlds
{
    /// <summary>A 30 × 30 m walled room, three spawn points 12 m out, her start 12 m south facing north; two waves; restock spots near her.</summary>
    public const string Room = """
        name test
        number 90
        floor at=0,-1,0 size=30,1,30 tex=FLOOR
        wall at=0,-1,-15.5 size=32,6,1 tex=WALL
        wall at=0,-1,15.5 size=32,6,1 tex=WALL
        wall at=-15.5,-1,0 size=1,6,30 tex=WALL
        wall at=15.5,-1,0 size=1,6,30 tex=WALL
        light ambient color=0.5,0.5,0.5
        spawn north at=0,0,-12
        spawn east at=12,0,0 facing=270
        spawn west at=-12,0,0 facing=90
        player_start at=0,0,12 facing=180
        restock ammo at=-2,0.3,10
        restock cell at=2,0.3,10
        wave 1
          spawn a class=konoko_generic at=north hypo=yes
          spawn b class=konoko_generic at=east
          pause 2
        wave 2
          spawn c class=konoko_generic at=west weapon=pistol
        """;

    /// <summary>One spawn point 3 m in front of her: an enemy there has reached her at once.</summary>
    public const string Close = """
        name close
        number 90
        floor at=0,-1,0 size=20,1,20 tex=FLOOR
        spawn near at=0,0,2
        player_start at=0,0,5 facing=180
        wave 1
          spawn a class=konoko_generic at=near
          spawn b class=konoko_generic at=near
        wave 2
          spawn c class=konoko_generic at=near
        """;

    public static ChallengeLevel Parse(string text) => ChallengeParser.Parse(text, "test.level");

    public static LevelData Data(ChallengeLevel level, Armory? armory = null) =>
        ChallengeData.Create(level, ChallengeRoomBuilder.Build(level, new Dictionary<string, Texture>(), _ => { }), new ChallengeAssets
        {
            Setups = new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.Konoko },
            Armory = armory ?? Armory.Empty,
        });

    /// <summary>A started world over <paramref name="data"/> on the room's boxes, scripts off, as Play runs a challenge.</summary>
    public static LevelWorld World(LevelData data, Difficulty difficulty = Difficulty.Normal)
    {
        var box = ChallengeRoomBuilder.BoxWorld(data.Challenge!);
        var world = new LevelWorld(data, box, box, new LevelWorldOptions { Scripts = false, Difficulty = difficulty });
        world.Start();
        return world;
    }

    public static LevelWorld World(ChallengeLevel level, Armory? armory = null) => World(Data(level, armory));
}
