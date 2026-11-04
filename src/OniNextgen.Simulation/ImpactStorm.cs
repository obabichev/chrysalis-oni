using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A measuring tool (<c>--impact-storm=N</c>, particles.md R-ImpactDecal): N shots a second fly from the fighter in random
/// directions, the real particle classes of every impact decal, so a heavy firefight's walls fill up through the real
/// path (sweep, HitWall, impact table, decal). The fighter is made invincible; the numbers come from a fixed seed.
/// </summary>
public sealed class ImpactStorm
{
    /// <summary>
    /// A firefight's mix: bullet holes (w1, w2) mostly, bolt burns (w8), small burns (w7) and a scorch (w11's grenade) now and
    /// then (a grenade's effects are hundreds of particles).
    /// </summary>
    public static readonly string[] Classes =
    {
        "w2_sap_p01", "w2_sap_p01", "w1_tap_p01", "w2_sap_p01", "w2_sap_p01", "w7_scc_p00", "w2_sap_p01", "w2_sap_p01",
        "w1_tap_p01", "w2_sap_p01", "w8_mbo_p01", "w2_sap_p01", "w2_sap_p01", "w7_scc_p00", "w2_sap_p01", "w2_sap_p01",
        "w1_tap_p01", "w2_sap_p01", "w2_sap_p01", "w7_scc_p00", "w2_sap_p01", "w2_sap_p01", "w8_mbo_p01", "w2_sap_p01",
        "w2_sap_p01", "w1_tap_p01", "w2_sap_p01", "w2_sap_p01", "w7_scc_p00", "w2_sap_p01", "w2_sap_p01", "w11_ba1_p01",
    };

    /// <summary>Units per tick, and how far from her body a shot starts.</summary>
    private const float Speed = 15, Start = 6;

    private readonly CombatWorld _world;
    private readonly Fighter _center;
    private readonly int _perSecond;
    private int _ticks;
    private readonly Random _random = new(4242);
    private int _next;

    public ImpactStorm(CombatWorld world, Fighter center, int perSecond)
    {
        _world = world;
        _center = center;
        _perSecond = perSecond;
        center.Invincible = true;
    }

    /// <summary>One tick's shots.</summary>
    public void Fire()
    {
        var at = _center.HitSpheres()[(int)Bone.Chest].Center;
        _ticks++;
        int shots = _ticks * _perSecond / 60 - (_ticks - 1) * _perSecond / 60;
        for (int i = 0; i < shots; i++)
        {
            if (_world.Particles.Library.Find(Classes[_next++ % Classes.Length]) is not { } shot) continue;
            float z = _random.NextSingle() * 2 - 1, angle = _random.NextSingle() * 2 * MathF.PI, r = MathF.Sqrt(1 - z * z);
            var direction = new Vector3(r * MathF.Cos(angle), z, r * MathF.Sin(angle));
            var flying = _world.Particles.Create(shot, at + direction * Start, ParticleMath.Frame(direction, Vector3.UnitY), direction * Speed, owner: _center);
            if (flying is not null) flying.StartSweepAt = at;   // R-MuzzleSweep: never from under the floor when she lies on it
        }
    }
}
