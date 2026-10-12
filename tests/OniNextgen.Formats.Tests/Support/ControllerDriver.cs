using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Runs a controller tick by tick and records which animation played on each tick.</summary>
public sealed class ControllerDriver
{
    public ControllerDriver(MovementSet moves, ICollisionWorld? world = null, Vector3 position = default, float facing = 0,
        ControllerSettings? settings = null)
    {
        World = world ?? BoxCollisionWorld.Flat();
        Controller = new CharacterController(moves, position, facing, settings);
    }

    public CharacterController Controller { get; }
    public ICollisionWorld World { get; }

    /// <summary>Short animation names, one per tick run so far.</summary>
    public List<string> Played { get; } = new();

    /// <summary>Forward along +Z (facing 0), +X (90° left) and so on.</summary>
    public static readonly Vector2 North = new(0, 1), West = new(1, 0), South = new(0, -1), East = new(-1, 0);

    public ControllerDriver Run(MovementIntent intent, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            Controller.Step(intent, World);
            Played.Add(Controller.Animation.ShortName);
        }
        return this;
    }

    public ControllerDriver Idle(int ticks) => Run(MovementIntent.None, ticks);

    /// <summary>Runs until <paramref name="done"/> holds (at most <paramref name="limit"/> ticks); returns the ticks it took.</summary>
    public int RunUntil(MovementIntent intent, Func<CharacterController, bool> done, int limit = 2000)
    {
        for (int i = 1; i <= limit; i++)
        {
            Run(intent, 1);
            if (done(Controller)) return i;
        }
        throw new Xunit.Sdk.XunitException($"condition not reached in {limit} ticks; last animation {Controller.Animation.ShortName}");
    }

    /// <summary>The distinct animations in the order they started (consecutive repeats collapsed).</summary>
    public List<string> Sequence()
    {
        var result = new List<string>();
        foreach (var name in Played)
            if (result.Count == 0 || result[^1] != name) result.Add(name);
        return result;
    }

    public static MovementIntent Move(Vector2 direction, bool walk = false, bool sprint = false, bool jump = false,
        bool crouch = false) => new(direction, walk, sprint, jump, crouch);
}
