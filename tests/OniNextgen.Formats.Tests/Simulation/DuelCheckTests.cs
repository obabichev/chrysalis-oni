using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

public class DuelCheckTests
{
    [Fact]
    public void A_fight_on_open_ground_where_both_get_hurt_passes()
    {
        var (d, k, p) = CombatDriver.Duel(30);
        p.Brain = new SparringBrain(new SparringSettings { Aggression = 1, Seed = 5 });
        d.Scripts[k.Id] = t => new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: t % 90 == 60), Punch: t % 90 is 0 or 10 or 30,
            Kick: t % 90 == 60, Target: p);
        var check = new DuelCheck(k, p);
        d.Run(1200, w => check.Record(w, w.Level));
        Assert.Empty(check.Failures(fps: 120));
        Assert.True(check.Hits > 0);
        Assert.StartsWith("ok · 1200 ticks", check.Summary(120));
    }

    [Fact]
    public void A_duel_where_one_side_is_never_hurt_or_the_frame_rate_is_low_fails()
    {
        var (d, k, p) = CombatDriver.Duel(60);
        var check = new DuelCheck(k, p);
        d.Run(60, w => check.Record(w, w.Level));
        Assert.Equal(new[] { "konoko lost no health", "konoko lost no health", "40 FPS" }, check.Failures(fps: 40));
        Assert.StartsWith("FAILED (", check.Summary(40));
    }

    [Fact]
    public void Fighters_inside_the_level_or_inside_each_other_are_counted()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-5, 0, 18), new Vector3(5, 30, 22));   // a pillar around b
        var d = new CombatDriver(level);
        var a = d.Add(Vector3.Zero, 0);
        var b = d.Add(new Vector3(0, 0, 20), MathF.PI, team: Teams.Syndicate, floorSearch: null);
        var check = new DuelCheck(a, b);
        check.Record(d.World, level);
        Assert.Equal(1, check.InsideTicks);
        Assert.Equal(0, check.OverlapTicks);
        var c = d.Add(new Vector3(1, 0, 0), 0, team: Teams.Syndicate, floorSearch: null);                          // standing inside a
        check.Record(d.World, level);
        Assert.Equal(1, check.OverlapTicks);
        Assert.Equal(2, check.Ticks);
    }
}
