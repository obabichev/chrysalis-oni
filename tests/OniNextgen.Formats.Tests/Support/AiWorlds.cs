using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// The real classes of level 1 of a data set (Konoko's and the guards' setups with their animations, footsteps and
/// class AI blocks), its combat profiles, particles (the impact-effect table with its AI sounds), game sounds (the
/// classes' footstep impacts) and Konoko's floor texture, for AI scenarios on box worlds (spec §4).
/// </summary>
public sealed record AiClasses(IReadOnlyDictionary<string, FighterSetup> Setups, ParticleLibrary? Particles, GameSoundSources GameSounds,
    IReadOnlyDictionary<int, CombatProfile> CombatProfiles, string PlayerClass, string Floor);

/// <summary>
/// Box worlds for the AI scenarios (spec §4): a floor of level 1's floor texture (the footsteps' Default material) with
/// walls, glass and a door piece; Konoko at the origin facing +Z; guards placed by name (spawned by <c>main</c>).
/// </summary>
public static class AiWorlds
{
    /// <summary>The floor of level 1's training room: Hard, whose footsteps are the Default material's (walk 25, run 80, sprint 100).</summary>
    public const string FloorTexture = "TR_FLR_03";

    /// <summary>The real classes of level 1 (scripts not loaded).</summary>
    public static AiClasses Classes(GameData data)
    {
        using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
        return new AiClasses(level.Setups, level.Particles, level.GameSounds, level.CombatProfiles,
            level.Placements.Single(p => p.IsPlayer).ClassName, FloorTexture);
    }

    /// <summary>A floor (y 0) of <paramref name="texture"/> 1000 units each way.</summary>
    public static BoxCollisionWorld Room(string? texture = FloorTexture) =>
        new BoxCollisionWorld().Add(new Vector3(-1000, -10, -1000), new Vector3(1000, 0, 1000), texture);

    /// <summary>
    /// <see cref="Room"/> split by a wall across z <paramref name="z"/> (60 high) with a doorway x −10..10 that
    /// <paramref name="door"/> (a door at x 0 and that z, e.g. DoorTests.Door) fills: its piece as a box and as
    /// collision triangles, so hearing finds its panel (<see cref="DoorState.Crosses"/>); and the matching navigation
    /// (added in Task 7): two rooms of 4-unit cells over x −100..100, z <paramref name="z"/> − 200 .. z + 200, a row of
    /// near-wall cells along each side of the wall, the doorway a door-frame connection.
    /// </summary>
    public static (BoxCollisionWorld Collision, LevelPieces Pieces, LevelCollision Faces, LevelNavigation Navigation) TwoRoomsWithDoor(
        LevelDoor door, float z)
    {
        var key = new PieceKey(PieceKind.Door, (int)door.Object.ObjectId);
        var collision = Room()
            .Add(new Vector3(-1000, 0, z - 1), new Vector3(-10, 60, z + 1))
            .Add(new Vector3(10, 0, z - 1), new Vector3(1000, 60, z + 1))
            .Add(new Vector3(-10, 30, z - 1), new Vector3(10, 60, z + 1))
            .AddPiece(key, new Box(new Vector3(-10, 0, z - 0.5f), new Vector3(10, 30, z + 0.5f)));
        var corners = new[] { new Vector3(-10, 0, z), new Vector3(10, 0, z), new Vector3(10, 30, z), new Vector3(-10, 30, z) };
        var faces = new LevelCollision(Array.Empty<Vector3>(), 0)
        {
            Pieces = new Dictionary<PieceKey, PieceFaces>
            {
                [key] = new(new[] { corners[0], corners[1], corners[2], corners[0], corners[2], corners[3] }
                    .Select(c => c * OniSpace.Scale).ToArray(), new string?[2]),
            },
        };
        var rows = new List<string>();
        for (int r = 0; r <= 100; r++)
            rows.Add(r == 50 ? new string('=', 23) + new string('D', 5) + new string('=', 23)
                : r is 49 or 51 ? new string(',', 51) : new string('.', 51));
        var navigation = NavWorlds.FromMap(4, new Vector2(-100, z - 200), rows.ToArray());
        return (collision, new LevelPieces(new[] { new LevelPiece(key, new[] { 0 }, null, true) }), faces, navigation);
    }

    /// <summary>
    /// A guard placement of <paramref name="className"/> (team Syndicate, CMBT 0, idle job) at <paramref name="at"/> facing
    /// <paramref name="facingDegrees"/> (0: +Z), with <paramref name="alert"/> as its initial and minimum alert (job start
    /// low, investigate medium), not present until <c>main</c> spawns it.
    /// </summary>
    public static CharacterPlacement Guard(uint id, string name, string className, Vector3 at, float facingDegrees,
        CharacterAlert alert = CharacterAlert.Low) =>
        new(id, className, name, "", at, facingDegrees, CharacterFlags.NotInitiallyPresent, CharacterTeam.Syndicate)
        {
            CombatId = 0,
            Alert = new[] { alert, alert, CharacterAlert.Low, CharacterAlert.Medium },
        };

    /// <summary>
    /// A started level world on <paramref name="collision"/> (with <paramref name="navigation"/>, added in Task 7; none:
    /// the straight 5a movers and the interim hearing): Konoko (her real class) at the origin facing +Z, the guards spawned.
    /// </summary>
    public static LevelWorld World(AiClasses classes, BoxCollisionWorld collision, IReadOnlyList<CharacterPlacement> guards,
        string main = "", IReadOnlyList<LevelDoor>? doors = null, LevelPieces? pieces = null, LevelCollision? faces = null,
        LevelNavigation? navigation = null)
    {
        var player = new CharacterPlacement(1, classes.PlayerClass, "konoko", "", Vector3.Zero, 0, CharacterFlags.IsPlayer, CharacterTeam.Konoko);
        string spawns = string.Concat(guards.Select(g => $"ai2_spawn {g.Name}\n"));
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{spawns}{main}\n}}" },
            placements: new[] { player }.Concat(guards).ToList(), objects: LevelWorlds.Objects(doors: doors), pieces: pieces,
            collision: faces, particles: classes.Particles, gameSounds: classes.GameSounds, setups: classes.Setups,
            combatProfiles: classes.CombatProfiles, navigation: navigation);
        var world = LevelWorlds.World(data, collision: collision);
        world.Start();
        return world;
    }

    /// <summary>The scripted brain of <paramref name="name"/>.</summary>
    public static ScriptedBrain Brain(LevelWorld world, string name) => (ScriptedBrain)world.Characters.Find(BslValue.Of(name))!.Brain;

    /// <summary>The player's controls for moving along the world direction <paramref name="toward"/> (x, z); zero stands.</summary>
    public static PlayerInput Move(Vector2 toward, bool walk = false, bool sprint = false)
    {
        if (toward == Vector2.Zero) return new PlayerInput(0, 0, 0);
        float yaw = MathF.Atan2(-toward.X, -toward.Y);   // the camera looks along the move: forward is "into the screen"
        return new PlayerInput(1, 0, yaw, Walk: walk, Sprint: sprint);
    }

    /// <summary>One tick with the player moving towards <paramref name="to"/> (walking, running or sprinting) until within 1 unit, then standing.</summary>
    public static void StepToward(LevelWorld world, Vector3 to, bool walk = false, bool sprint = false)
    {
        var at = world.Player!.Position;
        var d = new Vector2(to.X - at.X, to.Z - at.Z);
        world.PlayerBrain.Input = d.Length() > 1 ? Move(Vector2.Normalize(d), walk, sprint) : Move(Vector2.Zero);
        world.Step();
    }
}
