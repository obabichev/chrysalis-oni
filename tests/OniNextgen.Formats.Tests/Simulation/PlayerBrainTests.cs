using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The player's brain and the combat stance (spec §3.2, §8): no target lock, she faces the camera while fighting.</summary>
public class PlayerBrainTests
{
    /// <summary>Camera yaws (Godot's convention): looking along +Z (her spawn facing) and along +X.</summary>
    private const float LookNorth = MathF.PI, LookEast = -MathF.PI / 2;

    private static (CombatDriver D, Fighter Konoko, PlayerBrain Brain) Player()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var brain = new PlayerBrain();
        k.Brain = brain;
        return (d, k, brain);
    }

    /// <summary>Feeds the brain <paramref name="input"/> (by tick, 1 = the first one run) for <paramref name="ticks"/> world steps.</summary>
    private static void Play(CombatDriver d, PlayerBrain brain, Func<int, PlayerInput> input, int ticks)
    {
        for (int t = 1; t <= ticks; t++)
        {
            brain.Input = input(t);
            d.Run(1);
        }
    }

    private static void AssertClose(Vector2 expected, Vector2 actual) =>
        Assert.True(Vector2.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");

    [Fact]
    public void Outside_a_fight_the_controls_are_camera_relative_and_she_turns_toward_her_move()
    {
        var (d, k, brain) = Player();
        d.Add(new Vector3(0, 0, 15), MathF.PI, team: 1);                    // an opponent close in front locks nothing
        brain.Input = new PlayerInput(Forward: 1, Right: 0, CameraYaw: MathF.PI / 2);
        var intent = brain.Think(d.World, k);
        Assert.Null(intent.Target);
        Assert.Null(intent.Move.Face);
        Assert.False(brain.InStance);
        AssertClose(MovementIntent.FromCamera(1, 0, MathF.PI / 2), intent.Move.Direction);
    }

    [Fact]
    public void Without_attacks_drops_the_held_punch_and_kick_and_keeps_the_rest()
    {
        // While the F10 panel frees the mouse, a click in the world must not attack (PlayMode.MouseFree).
        var held = new PlayerInput(1, -1, 0.5f, Walk: true, Sprint: true, Jump: true, Crouch: true, Punch: true, Kick: true);
        Assert.Equal(held with { Punch = false, Kick = false }, held.WithoutAttacks());

        var (d, k, brain) = Player();
        brain.Input = held.WithoutAttacks();
        var intent = brain.Think(d.World, k);
        Assert.False(intent.Punch);
        Assert.False(intent.Kick);
    }

    [Fact]
    public void A_press_starts_the_stance_she_attacks_toward_the_camera_heading_and_the_stance_ends_with_the_fight_mode_timer()
    {
        var (d, k, brain) = Player();                                       // she faces +Z, the camera looks along +X
        Play(d, brain, t => new PlayerInput(0, 0, LookEast, Punch: t == 1), 1);
        Assert.True(brain.InStance);
        Assert.Equal("KONCOMcomb_p", k.Controller.Animation.ShortName);
        Assert.Equal(MathF.PI / 2, k.Facing, 4);                           // the jab starts facing the camera heading

        Play(d, brain, _ => new PlayerInput(0, 0, LookEast), CombatStats.Konoko.FightModeTicks - 2);
        Assert.True(brain.InStance);
        Play(d, brain, _ => new PlayerInput(0, 0, LookEast), 2);
        Assert.False(brain.InStance);                                       // 300 ticks after the press, nothing since
        Assert.Null(brain.Think(d.World, k).Move.Face);
    }

    [Fact]
    public void In_the_stance_W_S_A_D_with_an_attack_are_her_own_direction_attacks()
    {
        // The first press counts relative to the camera heading even before she has turned (R-StanceInput).
        var (d, k, brain) = Player();
        Play(d, brain, t => new PlayerInput(-1, 0, LookEast, Kick: t == 1), 1);
        Assert.Equal("KONCOMkick_bk", k.Controller.Animation.ShortName);
        Assert.Equal(MathF.PI / 2, k.Facing, 4);

        var (d2, k2, brain2) = Player();
        Play(d2, brain2, t => new PlayerInput(1, 0, LookEast, Punch: t == 1), 1);
        Assert.Equal("KONCOMpunch_fw", k2.Controller.Animation.ShortName);

        var (d3, k3, brain3) = Player();
        Play(d3, brain3, t => new PlayerInput(0, -1, LookNorth, Punch: t == 1), 1);
        Assert.Equal("KONCOMpunch_lt", k3.Controller.Animation.ShortName);
    }

    [Fact]
    public void Combos_need_no_target()
    {
        var (d, k, brain) = Player();
        var played = new List<string>();
        for (int t = 1; t <= 100; t++)
        {
            brain.Input = new PlayerInput(0, 0, LookEast, Punch: t is 1 or 10 or 25);
            d.Run(1);
            played.Add(k.Controller.Animation.ShortName);
        }
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_p" },
            played.Distinct().Where(n => n.StartsWith("KONCOMcomb")).ToList());
    }

    [Fact]
    public void Forward_and_punch_next_to_an_opponent_ahead_throws_him()
    {
        var (d, k, brain) = Player();
        var v = d.Add(new Vector3(0, 0, 10), MathF.PI, team: 1);
        Play(d, brain, _ => new PlayerInput(0, 0, LookNorth), 2);
        Play(d, brain, t => new PlayerInput(1, 0, LookNorth, Punch: t == 1), 1);
        Assert.Equal("KONCOMthrow_fw_p", k.Controller.Animation.ShortName);
        Assert.Same(k, v.ThrownBy);
    }

    [Fact]
    public void In_the_stance_she_turns_to_the_camera_heading_and_S_backs_away_with_the_back_run()
    {
        var (d, k, brain) = Player();
        Play(d, brain, t => new PlayerInput(0, 0, LookEast, Punch: t == 1), 60);   // a jab, then let it end
        Play(d, brain, _ => new PlayerInput(-1, 0, LookEast), 40);
        Assert.InRange(k.Facing, MathF.PI / 2 - 0.05f, MathF.PI / 2 + 0.05f);
        Assert.StartsWith("KONOKOrun_bk", k.Controller.Animation.ShortName);
        Assert.True(k.Position.X < -5, $"she should back away along −X, at {k.Position}");
    }

    [Fact]
    public void Reset_leaves_the_stance_started_by_a_press()
    {
        var (d, k, brain) = Player();
        Play(d, brain, t => new PlayerInput(0, 0, LookEast, Punch: t == 1), 1);
        Assert.False(k.InCombat);                                           // a jab into the air deals no hit
        brain.Reset();
        Assert.False(brain.InStance);
        brain.Input = new PlayerInput(0, 0, LookEast);
        Assert.Null(brain.Think(d.World, k).Move.Face);
    }
}
