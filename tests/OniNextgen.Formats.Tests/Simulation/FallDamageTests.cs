using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-FallDamage (movement.md §5.4): a landing from more than the class's MaxNoDamageFallingHeight (45) above it hurts,
/// (h − 45) / (135 − 45) × the class's base health; from more than MaxDamageFallingHeight (135) it kills, with the dead
/// landing. Konoko (200 health) walks off a tower onto a wide floor.
/// </summary>
public class FallDamageTests
{
    /// <summary>A 40 × 40 tower <paramref name="height"/> high on a wide floor at 0; Konoko on it, walking north off it.</summary>
    private static (CombatDriver Driver, Fighter Konoko) Tower(float height)
    {
        var level = new BoxCollisionWorld().Add(new Vector3(-20, -10, -20), new Vector3(20, height, 20))
            .Add(new Vector3(-500, -10, -500), new Vector3(500, 0, 500));
        var d = new CombatDriver(level);
        var konoko = d.Add(new Vector3(0, height, 0), 0);
        d.Hold(konoko, new CombatIntent(Move(North)));
        d.RunUntil(() => !konoko.Controller.OnFloor);
        d.Hold(konoko, CombatIntent.None);
        return (d, konoko);
    }

    private static void Land(CombatDriver d, Fighter f)
    {
        d.RunUntil(() => f.Controller.OnFloor && f.Controller.Position.Y < 1);
        d.Run(2);
    }

    [Fact]
    public void A_fall_of_45_units_or_less_does_no_damage()
    {
        var (d, konoko) = Tower(40);
        Land(d, konoko);
        Assert.Equal(200, konoko.Health);
        Assert.False(konoko.HurtFired);
    }

    [Fact]
    public void A_fall_between_45_and_135_units_takes_its_share_of_the_base_health()
    {
        var (d, konoko) = Tower(100);
        var events = new List<CharacterEventKind>();
        d.RunUntil(() =>
        {
            events.AddRange(d.World.CharacterEvents.Where(e => e.Fighter == konoko).Select(e => e.Kind));
            return konoko.Controller.OnFloor;
        });
        Assert.Equal(100, konoko.Controller.LastFallHeight, 1);
        Assert.Equal(200 - 122, konoko.Health);   // (100 − 45) / 90 × 200 = 122.2
        Assert.True(konoko.HurtFired);
        Assert.True(konoko.Alive);
        d.Run(1);
        Assert.Equal(AnimationType.LandHard, konoko.Controller.Animation.Type);
    }

    [Fact]
    public void A_fall_of_more_than_135_units_kills_with_the_dead_landing()
    {
        var (d, konoko) = Tower(150);
        var died = false;
        d.RunUntil(() =>
        {
            died |= d.World.CharacterEvents.Any(e => e.Fighter == konoko && e.Kind == CharacterEventKind.Died);
            return konoko.Controller.OnFloor;
        });
        d.Run(1, w => died |= w.CharacterEvents.Any(e => e.Fighter == konoko && e.Kind == CharacterEventKind.Died));
        Assert.True(died);
        Assert.False(konoko.Alive);
        Assert.Equal(AnimationType.LandDead, konoko.Controller.Animation.Type);
        d.Run(120);
        Assert.Equal(AnimationState.FallenFront, konoko.Controller.State);   // she stays down
    }

    [Fact]
    public void Invincible_and_unkillable_characters_survive_a_lethal_fall()
    {
        var (d, konoko) = Tower(150);
        konoko.Invincible = true;
        Land(d, konoko);
        Assert.Equal(200, konoko.Health);

        var (d2, other) = Tower(150);
        other.Unkillable = true;
        Land(d2, other);
        Assert.Equal(1, other.Health);
        Assert.True(other.Alive);
    }

    [Fact]
    public void A_teleport_starts_the_fall_again_where_she_is_put()
    {
        // Moved (chr_teleport, the harness's moves) from high in the air to just above the floor: the fall is the short one.
        var (d, konoko) = Tower(300);
        d.Run(20);
        konoko.Controller.Teleport(new Vector3(0, 10, 60));
        Land(d, konoko);
        Assert.Equal(200, konoko.Health);
        Assert.InRange(konoko.Controller.LastFallHeight, 0, 11);
    }
}
