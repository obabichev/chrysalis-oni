using System;
using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-LaserSight (docs/formats/weapons.md §7): the laser leaves the drawn gun along its barrel; only a steady pose's
/// small aiming error is taken out so it meets the crosshair, and a gun swung by a kick, punch, recoil or reload
/// carries the laser with it (playtest 4: the laser stayed on the aim point while the gun moved).
/// </summary>
public class LaserSightTests
{
    private static readonly Vector3 Origin = new(0, 10, 0);

    /// <summary>The aim point 100 units from the muzzle, <paramref name="degrees"/> to the left of a barrel along +Z.</summary>
    private static Vector3 AimAt(float degrees)
    {
        float r = degrees * MathF.PI / 180;
        return Origin + 100 * new Vector3(MathF.Sin(r), 0, MathF.Cos(r));
    }

    private static float Degrees(Vector3 a, Vector3 b) =>
        MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1, 1)) * 180 / MathF.PI;

    [Theory]
    [InlineData(0)]
    [InlineData(3.5f)]
    [InlineData(5)]
    [InlineData(8)]
    public void A_steady_aiming_error_is_taken_out(float off)
    {
        var aim = AimAt(off);
        var direction = Weapon.LaserDirection(Origin, Vector3.UnitZ, aim);
        Assert.True(Degrees(direction, aim - Origin) < 0.01f);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(25)]
    [InlineData(40)]   // within MaxAimTurn: before the fix the laser still went to the aim point here
    [InlineData(90)]
    [InlineData(180)]
    public void A_swung_gun_carries_the_laser_along_its_barrel(float off)
    {
        var direction = Weapon.LaserDirection(Origin, Vector3.UnitZ, AimAt(off));
        Assert.True(Degrees(direction, Vector3.UnitZ) < 0.01f);
        Assert.Equal(1f, direction.Length(), 1e-4f);
    }

    [Fact]
    public void Between_the_two_the_laser_lets_go_of_the_aim_point_smoothly()
    {
        float last = 0;
        for (float off = 8; off <= 16.001f; off += 0.25f)
        {
            float fromBarrel = Degrees(Weapon.LaserDirection(Origin, Vector3.UnitZ, AimAt(off)), Vector3.UnitZ);
            Assert.InRange(fromBarrel, 0, 8.01f);
            if (off > 8) Assert.True(fromBarrel <= last + 1e-3f, $"{off}°: {fromBarrel} after {last}");
            last = fromBarrel;
        }
        Assert.True(Degrees(Weapon.LaserDirection(Origin, Vector3.UnitZ, AimAt(12)), Vector3.UnitZ) is > 3.9f and < 4.1f);
    }

    [Fact]
    public void An_aim_point_on_the_muzzle_leaves_the_barrel()
    {
        Assert.Equal(Vector3.UnitZ, Weapon.LaserDirection(Origin, Vector3.UnitZ, Origin));
    }
}
