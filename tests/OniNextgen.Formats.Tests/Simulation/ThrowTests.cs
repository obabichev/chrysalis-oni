using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Throws (throws-and-inputs.md §5 and its §9 oracles) on Konoko's synthetic set.</summary>
public class ThrowTests
{
    /// <summary>Konoko presses forward + punch (or kick) once; the victim stands <paramref name="distance"/> ahead.</summary>
    private static (CombatDriver D, Fighter K, Fighter V) Grab(float distance, bool kick = false, float victimFacing = MathF.PI,
        ICollisionWorld? level = null)
    {
        var (d, k, v) = CombatDriver.Duel(distance, level, bFacing: victimFacing);
        d.Run(2);
        d.Press(k, punch: !kick, kick: kick, direction: North);
        d.Run(1);
        return (d, k, v);
    }

    [Fact]
    public void Forward_punch_next_to_a_victim_facing_her_is_the_forward_throw_and_places_the_victim_by_the_data()
    {
        var (d, k, v) = Grab(10);
        Assert.Equal("KONCOMthrow_fw_p", k.Controller.Animation.ShortName);
        Assert.Equal("KONCOMthrow_fw_p_tgt", v.Controller.Animation.ShortName);   // from the thrower's collection
        Assert.Same(k, v.ThrownBy);
        Assert.Equal(MathF.PI, MathF.Abs(v.Facing), 4);                         // thrower's facing + π: face to face
        Assert.False(v.Collides);
        var spot = Throws.Spot(k, k.Controller.Animation.Throw!);
        Assert.True(Vector3.Distance(new Vector3(-0.67f, 0, 9.76f), spot - k.Position) < 1e-4f);   // x left, z forward
        d.Run(7);
        // After the 8-tick slide she stands at the spot, moved only by her animation's own root motion since.
        Assert.True(Vector3.Distance(spot, v.Position) < 2.5f, $"victim at {v.Position}, spot {spot}");
    }

    [Fact]
    public void The_victim_takes_the_throw_damage_at_its_frame_and_ends_knocked_down()
    {
        var (d, k, v) = Grab(10);
        var damage = new List<HitEvent>();
        d.Run(200, w => damage.AddRange(w.Hits.Where(h => h.Outcome == HitOutcome.Thrown)));
        var hit = Assert.Single(damage);
        Assert.Equal((20, 42, k), (hit.Damage, hit.Frame, hit.Attacker));
        Assert.Equal(180, v.Health);
        Assert.Equal(S.FallenFront, v.Controller.State);
        Assert.True(v.Collides);
        Assert.Equal(200, k.Health);
    }

    /// <summary>R-Shield: the force shield stops weapons only; a throw goes straight to health.</summary>
    [Fact]
    public void A_force_shield_takes_nothing_of_a_throw()
    {
        var (d, k, v) = Grab(10);
        v.Inventory.Shields = 100;
        var damage = new List<HitEvent>();
        d.Run(200, w => damage.AddRange(w.Hits.Where(h => h.Outcome == HitOutcome.Thrown)));
        Assert.Equal(20, Assert.Single(damage).Damage);
        Assert.Equal((180, 100), (v.Health, v.Inventory.Shields));
        Assert.Equal(int.MinValue, v.ShieldHitAt);
    }

    [Fact]
    public void A_victim_killed_by_the_throw_damage_finishes_the_throw_and_stays_down()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var frail = d.Add(new Vector3(0, 0, 10), MathF.PI, team: Teams.Syndicate, health: 15);   // the throw deals 20
        d.Run(2);
        d.Press(k, punch: true, direction: North);
        d.Run(1);
        Assert.Equal("KONCOMthrow_fw_p_tgt", frail.Controller.Animation.ShortName);
        d.Hold(frail, new CombatIntent(Move(new Vector2(0, -1))));             // she would get up and run if she could
        d.Run(400);
        Assert.False(frail.Alive);
        Assert.Equal(S.FallenFront, frail.Controller.State);                   // the throw ran to its end, then she stayed down
        Assert.Equal("KONCOMfallen_front", frail.Controller.Animation.ShortName);
    }

    [Fact]
    public void From_behind_it_is_the_backward_throw()
    {
        var (d, k, v) = Grab(10, victimFacing: 0);
        Assert.Equal("KONCOMthrow_bk", k.Controller.Animation.ShortName);
        Assert.Equal("KONCOMthrow_bk_tgt", v.Controller.Animation.ShortName);
        Assert.Equal(0f, v.Facing, 4);                                          // angle 0: both face the same way
        d.Run(100);
        Assert.Equal(170, v.Health);                                            // −30 at frame 70
    }

    [Fact]
    public void Out_of_a_throws_range_the_press_is_the_direction_attack()
    {
        var (_, k, v) = Grab(12.5f);
        Assert.Equal("KONCOMpunch_fw", k.Controller.Animation.ShortName);       // throw_fw_p reaches 12
        var (_, k2, v2) = Grab(12.5f, kick: true);
        Assert.Equal("KONCOMthrow_fw_k", k2.Controller.Animation.ShortName);    // throw_fw_k reaches 15
        Assert.Equal("KONCOMthrow_fw_k_tgt", v2.Controller.Animation.ShortName);
    }

    [Fact]
    public void Airborne_lying_or_invulnerable_victims_are_not_thrown()
    {
        var (d, k, v) = CombatDriver.Duel(10);
        v.Controller.TryStart(T.KnockdownHead, force: true);   // invulnerable, then lying down
        d.Run(60);
        Assert.Equal(S.FallenBack, v.Controller.State);
        d.Press(k, punch: true, direction: North);
        d.Run(1);
        Assert.Equal("KONCOMpunch_fw", k.Controller.Animation.ShortName);

        var (e, x, y) = CombatDriver.Duel(10);
        e.Hold(y, new CombatIntent(new MovementIntent(Vector2.Zero, Jump: true)));
        e.Run(10);
        Assert.False(y.Controller.OnFloor);
        e.Press(x, punch: true, direction: North);
        e.Run(1);
        Assert.Equal("KONCOMpunch_fw", x.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_victim_whose_spot_is_inside_a_wall_is_not_thrown()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-30, 0, 5), new Vector3(-1.5f, 30, 15));   // the spot's left half
        var (_, k, v) = Grab(10, level: level);
        Assert.Equal("KONCOMpunch_fw", k.Controller.Animation.ShortName);
    }

    [Fact]
    public void Running_throws_take_running_victims_and_the_tackle_takes_one_running_away()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var v = d.Add(new Vector3(0, 0, 70), MathF.PI, team: Teams.Syndicate);
        d.Hold(k, new CombatIntent(Move(North))).Hold(v, new CombatIntent(Move(South)));
        d.RunUntil(() => Vector2.Distance(k.Ground, v.Ground) < 15);
        d.Scripts[k.Id] = t => new CombatIntent(Move(North), Kick: true);
        d.Run(1);
        Assert.Equal("KONCOMrun_thw_fw_k", k.Controller.Animation.ShortName);
        Assert.Equal("KONCOMrun_thw_fw_k_tgt", v.Controller.Animation.ShortName);
        d.Hold(k, new CombatIntent(Move(North)));
        d.Run(110);
        Assert.Equal(S.RunningLeftDown, k.Controller.State is S.RunningLeftDown or S.RunningRightDown ? S.RunningLeftDown : k.Controller.State);

        var e = new CombatDriver();
        var x = e.Add(Vector3.Zero, 0);
        var y = e.Add(new Vector3(0, 0, 25), 0, team: Teams.Syndicate);                       // running away from her
        e.Hold(x, new CombatIntent(Move(North, sprint: true))).Hold(y, new CombatIntent(Move(North)));
        e.RunUntil(() => e.World.Tick > 40 && Vector2.Distance(x.Ground, y.Ground) < 18);
        e.Scripts[x.Id] = t => new CombatIntent(Move(North), Punch: true);
        e.Run(1);
        Assert.InRange(Vector2.Distance(x.Ground, y.Ground), 7, 20);
        Assert.Equal("KONCOMrun_tkl_bk_p", x.Controller.Animation.ShortName);
        Assert.Equal("KONCOMrun_tkl_bk_p_tgt", y.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_thrown_victim_hit_by_someone_else_takes_the_damage_and_the_throw_goes_on()
    {
        var (d, k, v) = Grab(10);
        d.Run(103);                                                             // throw_fw_p_tgt is invulnerable for frames 0–103
        Assert.False(v.Controller.Invulnerable);
        var other = d.Add(v.Position + new Vector3(12, 0, 0), -MathF.PI / 2, team: Teams.TCTF);   // to the victim's side, facing it
        other.Controller.TryStart(T.Punch, force: true);
        HitEvent? hit = null;
        d.Run(20, w => hit ??= w.Hits.FirstOrDefault(h => h.Attacker == other));
        Assert.NotNull(hit);
        Assert.Null(hit.Reaction);
        Assert.Equal("KONCOMthrow_fw_p_tgt", v.Controller.Animation.ShortName);
    }
}
