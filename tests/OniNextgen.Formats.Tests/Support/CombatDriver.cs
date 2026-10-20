using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// A combat world for the tests: Konoko-like fighters (<see cref="CombatAnimations.Konoko"/>) on a flat floor, run tick
/// by tick. <see cref="Duel"/> puts two of them face to face along the Z axis.
/// </summary>
public sealed class CombatDriver
{
    public static readonly FighterSetup Konoko = new() { Name = "konoko", Moves = CombatAnimations.Konoko(), Shape = StickHitShape.Instance };

    /// <summary>Konoko with her pistol and rifle stances and weapon overlays (<see cref="CombatAnimations.KonokoArmed"/>).</summary>
    public static readonly FighterSetup KonokoArmed = new() { Name = "konoko", Moves = CombatAnimations.KonokoArmed(), Shape = StickHitShape.Instance };

    public CombatDriver(ICollisionWorld? level = null, CombatSettings? settings = null, ParticleLibrary? particles = null) =>
        World = new CombatWorld(level ?? BoxCollisionWorld.Flat(), settings, particles);

    public CombatWorld World { get; }

    /// <summary>The script of each fighter, by id: a function of the tick (1 = the first tick run).</summary>
    public Dictionary<int, Func<int, CombatIntent>> Scripts { get; } = new();

    public Fighter Add(Vector3 position, float facing, int team = 0, FighterSetup? setup = null, int? health = null,
        float? floorSearch = 50) =>
        World.Spawn(setup ?? Konoko, position, facing,
            new DelegateBrain((w, f) => Scripts.TryGetValue(f.Id, out var s) ? s(w.Tick) : CombatIntent.None), team, health, floorSearch);

    /// <summary>Konoko at the origin facing +Z and a second fighter <paramref name="distance"/> ahead facing her.</summary>
    public static (CombatDriver Driver, Fighter A, Fighter B) Duel(float distance, ICollisionWorld? level = null,
        FighterSetup? b = null, float bFacing = MathF.PI)
    {
        var d = new CombatDriver(level);
        var first = d.Add(Vector3.Zero, 0, team: 0);
        var second = d.Add(new Vector3(0, 0, distance), bFacing, team: Teams.Syndicate, setup: b);
        return (d, first, second);
    }

    public CombatDriver Run(int ticks, Action<CombatWorld>? afterEach = null)
    {
        for (int i = 0; i < ticks; i++)
        {
            World.Step();
            afterEach?.Invoke(World);
        }
        return this;
    }

    /// <summary>Runs until <paramref name="done"/> holds (at most <paramref name="limit"/> ticks).</summary>
    public CombatDriver RunUntil(Func<bool> done, int limit = 2000)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done()) return this;
            World.Step();
        }
        throw new Xunit.Sdk.XunitException($"condition not reached in {limit} ticks");
    }

    /// <summary>Gives <paramref name="fighter"/> this intent from now on.</summary>
    public CombatDriver Hold(Fighter fighter, CombatIntent intent)
    {
        Scripts[fighter.Id] = _ => intent;
        return this;
    }

    /// <summary>Gives <paramref name="fighter"/> one press of a button this tick, then nothing.</summary>
    public CombatDriver Press(Fighter fighter, bool punch = false, bool kick = false, Vector2 direction = default,
        bool crouch = false, Fighter? target = null)
    {
        int at = World.Tick + 1;
        Scripts[fighter.Id] = tick => tick == at
            ? new CombatIntent(new MovementIntent(direction, Crouch: crouch), punch, kick, target)
            : new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: crouch), Target: target);
        return this;
    }
}
