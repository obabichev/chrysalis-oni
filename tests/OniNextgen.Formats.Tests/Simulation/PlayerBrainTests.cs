using System.Numerics;
using OniNextgen.Formats.Domain;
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
        d.Add(new Vector3(0, 0, 15), MathF.PI, team: Teams.Syndicate);                    // an opponent close in front locks nothing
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
        var v = d.Add(new Vector3(0, 0, 10), MathF.PI, team: Teams.Syndicate);
        Play(d, brain, _ => new PlayerInput(0, 0, LookNorth), 2);
        Play(d, brain, t => new PlayerInput(1, 0, LookNorth, Punch: t == 1), 1);
        Assert.Equal("KONCOMthrow_fw_p", k.Controller.Animation.ShortName);
        Assert.Same(k, v.ThrownBy);
    }

    [Fact]
    public void With_free_fight_movement_off_she_turns_to_the_camera_heading_and_S_backs_away_with_the_back_run()
    {
        var (d, k, brain) = Player();
        brain.MoveFreelyInFight = false;
        Play(d, brain, t => new PlayerInput(0, 0, LookEast, Punch: t == 1), 60);   // a jab, then let it end
        Play(d, brain, _ => new PlayerInput(-1, 0, LookEast), 40);
        Assert.InRange(k.Facing, MathF.PI / 2 - 0.05f, MathF.PI / 2 + 0.05f);
        Assert.StartsWith("KONOKOrun_bk", k.Controller.Animation.ShortName);
        Assert.True(k.Position.X < -5, $"she should back away along −X, at {k.Position}");
    }

    [Fact]
    public void In_the_unarmed_stance_she_runs_where_she_is_told_and_turns_back_to_the_camera_heading_when_she_stands()
    {
        var (d, k, brain) = Player();
        Play(d, brain, t => new PlayerInput(0, 0, LookEast, Punch: t == 1), 60);   // a jab, then let it end
        var start = k.Ground;
        Play(d, brain, _ => new PlayerInput(-1, 0, LookEast), 80);
        Assert.StartsWith("KONOKOrun_", k.Controller.Animation.ShortName);
        Assert.DoesNotContain("bk", k.Controller.Animation.ShortName);
        Assert.Equal(-MathF.PI / 2, k.Facing, 2);                          // the back of the camera heading: she turned round
        Assert.True(k.Ground.X < start.X - 20, $"she should run along −X, at {k.Position}");

        Play(d, brain, _ => new PlayerInput(0, 0, LookEast), 2);
        Assert.EndsWith("runstop", k.Controller.Animation.ShortName);
        Assert.Equal(-MathF.PI / 2, k.Facing, 2);                          // the stop runs out as out of the stance
        Play(d, brain, _ => new PlayerInput(0, 0, LookEast), 60);
        Assert.Equal(MathF.PI / 2, k.Facing, 2);
    }

    [Fact]
    public void An_attack_out_of_a_free_run_starts_from_the_camera_heading_with_her_stance_move()
    {
        var (d, k, brain) = Player();                                           // the camera looks along +Z
        Play(d, brain, t => new PlayerInput(0, 0, LookNorth, Punch: t == 1), 60);
        Play(d, brain, _ => new PlayerInput(0, -1, LookNorth), 60);
        Assert.Equal(MathF.PI / 2, k.Facing, 2);                                // she runs sideways, facing that way
        Play(d, brain, _ => new PlayerInput(0, -1, LookNorth, Punch: true), 1);
        Assert.Equal("KONOKOss_lt_punch", k.Controller.Animation.ShortName);
        Assert.Equal(0f, k.Facing, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Facing_the_camera_W_and_A_together_run_her_diagonally_sprint_or_not(bool sprint)
    {
        // Playtest d8: with a drawn weapon (or in a lesson, or a film) she faces the camera heading; W+A used to run her
        // straight ahead (a diagonal counted as its forward part), so a side key did nothing while she sprinted.
        var (d, k, brain) = ArmedPlayer(WeaponClasses.Pistol());
        var start = k.Ground;
        Play(d, brain, _ => new PlayerInput(1, -1, LookNorth, Sprint: sprint), 90);
        Assert.Equal(MathF.PI / 4, k.Facing, 2);                           // her body turned toward the move (R-DiagonalRun)
        Assert.True(k.Ground.X - start.X > 15 && k.Ground.Y - start.Y > 15, $"she should run along +X+Z, at {k.Position}");

        var (d2, k2, brain2) = Player();
        Play(d2, brain2, _ => new PlayerInput(1, 1, LookNorth, Sprint: sprint, FaceCamera: true), 90);
        Assert.Equal(-MathF.PI / 4, k2.Facing, 2);
        Assert.True(k2.Ground.X < -15 && k2.Ground.Y > 15, $"she should run along −X+Z, at {k2.Position}");
    }

    [Fact]
    public void The_diagonal_turn_is_asked_only_where_she_is_held_to_the_camera_and_not_with_the_trigger_held()
    {
        var (d, k, brain) = Player();
        brain.Input = new PlayerInput(1, -1, LookNorth);
        Assert.Equal(DiagonalMode.Off, brain.Think(d.World, k).Move.Diagonal);            // out of a fight: no facing at all
        brain.Input = new PlayerInput(1, -1, LookNorth, Punch: true);
        Assert.Equal(DiagonalMode.Off, brain.Think(d.World, k).Move.Diagonal);            // free fight movement runs her anyway
        brain.Input = new PlayerInput(1, -1, LookNorth, FaceCamera: true);
        var lesson = brain.Think(d.World, k).Move;
        Assert.Equal(DiagonalMode.Run, lesson.Diagonal);
        AssertClose(new Vector2(0, 1), lesson.Face!.Value);                                 // the heading stays the camera's
        brain.Input = new PlayerInput(1, -1, LookNorth, MouseTurn: true);
        Assert.Equal(DiagonalMode.Off, brain.Think(d.World, k).Move.Diagonal);

        var (d2, armed, brain2) = ArmedPlayer(WeaponClasses.Pistol());
        brain2.Input = new PlayerInput(1, -1, LookNorth);
        Assert.Equal(DiagonalMode.Run, brain2.Think(d2.World, armed).Move.Diagonal);
        brain2.Input = new PlayerInput(1, -1, LookNorth, Fire: true);
        Assert.Equal(DiagonalMode.Hold, brain2.Think(d2.World, armed).Move.Diagonal);
    }

    [Fact]
    public void Diagonal_facing_turns_toward_a_forward_or_back_diagonal_and_keeps_the_heading_for_a_side_move()
    {
        var north = new Vector2(0, 1);
        AssertClose(Vector2.Normalize(new Vector2(1, 1)), MoveDirections.DiagonalFacing(north, new Vector2(1, 1)));   // W+A
        AssertClose(Vector2.Normalize(new Vector2(-1, 1)), MoveDirections.DiagonalFacing(north, new Vector2(1, -1)));  // S+A: back run toward back-left
        AssertClose(north, MoveDirections.DiagonalFacing(north, new Vector2(1, 0)));                                    // A: the sidestep
        AssertClose(north, MoveDirections.DiagonalFacing(north, Vector2.Zero));
        AssertClose(north, MoveDirections.DiagonalFacing(north, new Vector2(0, -1)));                                   // S: the back run
    }

    [Fact]
    public void Only_the_unarmed_stance_moves_freely()
    {
        var (d, k, brain) = Player();
        brain.Input = new PlayerInput(1, 0, LookNorth);
        Assert.False(brain.Think(d.World, k).Move.FreeMove);                // out of a fight there is no facing to be free of
        brain.Input = new PlayerInput(1, 0, LookNorth, Punch: true);
        Assert.True(brain.Think(d.World, k).Move.FreeMove);
        brain.Input = new PlayerInput(1, 0, LookNorth, FaceCamera: true);   // a film faces the camera
        Assert.False(brain.Think(d.World, k).Move.FreeMove);
        brain.Input = new PlayerInput(1, 0, LookNorth, MouseTurn: true);    // locked keys: the mouse turns her
        Assert.False(brain.Think(d.World, k).Move.FreeMove);

        var (d2, armed, brain2) = ArmedPlayer(WeaponClasses.Pistol());
        brain2.Input = new PlayerInput(1, 0, LookNorth);
        Assert.False(brain2.Think(d2.World, armed).Move.FreeMove);          // a drawn weapon keeps aiming along the camera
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

    /// <summary>The player armed with a drawn (or holstered) weapon of <paramref name="weapon"/>'s class.</summary>
    private static (CombatDriver D, Fighter Konoko, PlayerBrain Brain) ArmedPlayer(WeaponClass weapon, bool drawn = true)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        k.Arm(new Weapon(weapon, weapon.Data.MaxShots), drawn);
        var brain = new PlayerBrain();
        k.Brain = brain;
        return (d, k, brain);
    }

    [Fact]
    public void Left_mouse_fires_when_armed_and_punches_when_not()
    {
        var (d, k, brain) = Player();
        brain.Input = new PlayerInput(0, 0, LookNorth, Fire: true);
        var unarmed = brain.Think(d.World, k);
        Assert.Equal((true, false), (unarmed.Punch, unarmed.Fire));

        var (d2, armed, brain2) = ArmedPlayer(WeaponClasses.Pistol());
        var partner = d2.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);
        var eye = new Vector3(0, 12, -20);
        brain2.Input = new PlayerInput(0, 0, LookNorth, Fire: true, Aim: new AimRay(eye, partner.Position + new Vector3(0, 10, 0) - eye));
        var intent = brain2.Think(d2.World, armed);
        Assert.Equal((false, true), (intent.Punch, intent.Fire));
        Assert.True(brain2.InStance);   // drawn: the combat stance without a press
        Assert.Same(partner, brain2.AimTarget);
        Assert.NotNull(intent.AimPoint);
        Play(d2, brain2, _ => brain2.Input, 1);
        Assert.Equal(1, armed.Weapon!.ShotsFired);

        var (d3, holstered, brain3) = ArmedPlayer(WeaponClasses.Pistol(), drawn: false);   // holstered: unarmed melee
        brain3.Input = new PlayerInput(0, 0, LookNorth, Fire: true);
        Assert.Equal((true, false), (brain3.Think(d3.World, holstered).Punch, brain3.Think(d3.World, holstered).Fire));
    }

    [Fact]
    public void F_punches_armed()
    {
        var (d, k, brain) = ArmedPlayer(WeaponClasses.Pistol());
        brain.Input = new PlayerInput(0, 0, LookNorth, Punch: true);
        var intent = brain.Think(d.World, k);
        Assert.Equal((true, false), (intent.Punch, intent.Fire));
        Play(d, brain, t => new PlayerInput(0, 0, LookNorth, Punch: t == 1), 2);
        Assert.Equal(0, k.Weapon!.ShotsFired);
        Assert.True(k.Controller.Animation.IsAttack);
    }

    [Fact]
    public void Middle_mouse_fires_the_secondary_mode()
    {
        var (d, k, brain) = ArmedPlayer(WeaponClasses.WaveMotion());
        Play(d, brain, t => new PlayerInput(0, 0, LookNorth, AltFire: t == 1), 2);
        Assert.Equal(19, k.Weapon!.Magazine);   // fire2: one round, no warm-up
        Assert.Equal(1f, k.Weapon.SlotParticles[2]!.Float("pulses"));
        Assert.Equal(0f, k.Weapon.SlotParticles[0]!.Float("starts"));

        Play(d, brain, t => new PlayerInput(0, 0, LookNorth, Reload: t == 1), 1);   // R: the WMC never reloads
        Assert.False(k.Reloading);
    }

    /// <summary>The ticks (1 = the first one run) on which the weapon fired over <paramref name="ticks"/> world steps.</summary>
    private static List<int> ShotTicks(CombatDriver d, PlayerBrain brain, Fighter k, Func<int, bool> fire, int ticks)
    {
        var shots = new List<int>();
        for (int t = 1; t <= ticks; t++)
        {
            brain.Input = new PlayerInput(0, 0, LookNorth, Fire: fire(t));
            int before = k.Weapon!.ShotsFired;
            d.Run(1);
            if (k.Weapon.ShotsFired > before) shots.Add(t);
        }
        return shots;
    }

    [Fact]
    public void Semi_automatic_w1_held_by_the_player_fires_once_per_press()
    {
        Assert.True(SemiAutomatic.Applies(WeaponClasses.Pistol("w1_tap")));
        Assert.False(SemiAutomatic.Applies(WeaponClasses.Pistol()));

        var (d, k, brain) = ArmedPlayer(WeaponClasses.Pistol("w1_tap"));
        Assert.Equal(new[] { 1 }, ShotTicks(d, brain, k, _ => true, 60));   // held: one shot, not five

        var (d2, k2, brain2) = ArmedPlayer(WeaponClasses.Pistol("w1_tap"));
        Assert.Equal(new[] { 1, 21 }, ShotTicks(d2, brain2, k2, t => t is >= 1 and <= 5 or >= 21 and <= 25, 60));
    }

    [Fact]
    public void Semi_automatic_press_during_the_cooldown_fires_when_it_ends()
    {
        var (d, k, brain) = ArmedPlayer(WeaponClasses.Pistol("w1_tap"));
        // Shot delay 12: a press on tick 6 waits and fires on tick 13, the first tick the weapon can fire again.
        Assert.Equal(new[] { 1, 13 }, ShotTicks(d, brain, k, t => t is 1 or 2 or 6, 40));
    }

    /// <summary>
    /// The player with w1_tap one round short and a spare clip reloads (R) on tick 1 (the trigger does not reach the
    /// weapon until the pause after the reload is over) and clicks fire on tick <paramref name="click"/>; the ticks it
    /// fired on, and the first tick the trigger reached the weapon again.
    /// </summary>
    private static (List<int> Shots, int Open) ClickDuringReload(int click)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        k.Arm(new Weapon(WeaponClasses.Pistol("w1_tap"), 9));
        k.Inventory.Clips = 1;
        var brain = new PlayerBrain();
        k.Brain = brain;
        var shots = new List<int>();
        int open = -1;
        for (int t = 1; t <= 120; t++)
        {
            if (open < 0 && t > 1 && k.CanPullTrigger) open = t;   // the brain of tick t sees the state after tick t − 1
            brain.Input = new PlayerInput(0, 0, LookNorth, Fire: t == click, Reload: t == 1);
            int before = k.Weapon!.ShotsFired;
            d.Run(1);
            if (k.Weapon.ShotsFired > before) shots.Add(t);
        }
        return (shots, open);
    }

    [Fact]
    public void Semi_automatic_press_she_cannot_use_waits_at_most_the_input_buffer()
    {
        var (none, open) = ClickDuringReload(0);
        Assert.Empty(none);
        Assert.True(open > 25, $"the reload blocks the trigger until tick {open}");
        Assert.Equal(new[] { open }, ClickDuringReload(open - 5).Shots);    // 5 ticks early: buffered, fires when it opens
        Assert.Equal(new[] { open }, ClickDuringReload(open - 8).Shots);    // the buffer's last tick
        Assert.Empty(ClickDuringReload(open - 9).Shots);
        Assert.Empty(ClickDuringReload(open - 20).Shots);                    // 20 ticks early: dropped
    }

    [Fact]
    public void Automatic_weapons_and_non_player_holders_keep_the_data_behaviour()
    {
        var (d, k, brain) = ArmedPlayer(WeaponClasses.Smg());   // w2 as the player: still automatic
        Assert.Equal(new[] { 1, 6, 11, 16, 21 }, ShotTicks(d, brain, k, t => t <= 21, 21));

        var (d2, k2, brain2) = ArmedPlayer(WeaponClasses.Pistol());   // a w1-like pistol of another name: automatic
        Assert.Equal(new[] { 1, 13, 25, 37, 49 }, ShotTicks(d2, brain2, k2, _ => true, 60));

        var d3 = new CombatDriver(null, null, WeaponClasses.Library());   // w1_tap under a non-player brain: automatic
        var ai = d3.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        ai.Arm(new Weapon(WeaponClasses.Pistol("w1_tap"), 10));
        d3.Scripts[ai.Id] = _ => new CombatIntent(MovementIntent.None, Fire: true);
        d3.Run(60);
        Assert.Equal(5, ai.Weapon!.ShotsFired);
    }
}
