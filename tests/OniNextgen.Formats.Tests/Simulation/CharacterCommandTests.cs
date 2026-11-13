using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using T = OniNextgen.Formats.Templates.AnimationType;
using F = OniNextgen.Formats.Templates.CharacterFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The character, inventory, item and input commands (scripted-characters.md §7.3, §9.1, §10; R-Keys, R-Active, R-Death).</summary>
public class CharacterCommandTests
{
    private static readonly FlagObject Flag7 = new(9007, new Vector3(-40, 0, 25), new Vector3(0, 270, 0), 0xFF00FF00, 7, "");

    /// <summary>
    /// A started level with the placements <c>thug</c> and <c>dummy</c> (spawned by <c>main</c>; <c>died</c> logs the
    /// name), flag 7, Konoko's class and the test armory (<c>pistol</c>, <c>rifle</c>, …), and the given extra functions.
    /// </summary>
    private static (LevelWorld World, List<string> Log) World(params string[] functions) => World(null, functions);

    /// <inheritdoc cref="World(string[])"/>
    /// <param name="player">The player's class setup (null: the default).</param>
    private static (LevelWorld World, List<string> Log) World(FighterSetup? player, params string[] functions)
    {
        var placements = new[]
        {
            LevelWorlds.Player(),
            SpawnTests.Placement(2, "thug"),
            SpawnTests.Placement(3, "dummy", x: 20) with { Weapon = "pistol", AmmoPercentage = 100 },
        };
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\nai2_spawn thug\nai2_spawn dummy\n}",
            "func void spawned(string who) { }",
            "func void died(string who) { dprint(\"died\"); dprint(who); }",
        }.Concat(functions).ToArray(), placements: placements, objects: LevelWorlds.Objects(flags: new[] { Flag7 }),
            armory: WeaponClasses.Armory(),
            setups: player is null ? null : new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = player }));
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        world.Start();
        return (world, log);
    }

    private static Fighter Get(LevelWorld world, string name) => world.Characters.Find(BslValue.Of(name), includeDead: true)!.Fighter;

    [Fact]
    public void Set_health_0_kills_and_the_die_script_runs_and_set_health_revives_a_death_locked_body()
    {
        var (world, log) = World("func void kill(void)\n{\nsleep 1\nchr_set_health thug 0\nchr_death_lock dummy 1\nchr_set_health dummy 0\n}");
        world.Scripts.Start("kill", "none", "test");
        world.Step();
        world.Step();
        var (thug, dummy) = (Get(world, "thug"), Get(world, "dummy"));
        Assert.False(thug.Alive);
        Assert.Equal(new[] { "died", "thug", "died", "dummy" }, log);
        Assert.True(dummy.DeathLocked);

        world.Scripts.Execute("chr_set_health dummy 50");   // "also dead": found though dead
        Assert.Equal((true, 50), (dummy.Alive, dummy.Health));
        world.Scripts.Execute("chr_full_health thug");
        Assert.Equal((true, thug.MaxHealth), (thug.Alive, thug.Health));
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Living_only_commands_do_not_find_the_dead()
    {
        var (world, _) = World();
        var thug = Get(world, "thug");
        thug.SetHealth(0);
        world.Scripts.Execute("chr_teleport thug 7");
        world.Scripts.Execute("chr_invincible thug 1");
        Assert.Equal(2, world.Log.MissingObjects["character thug"]);
        Assert.False(thug.Invincible);
        world.Scripts.Execute("chr_death_lock thug 1");   // also dead
        Assert.True(thug.DeathLocked);
    }

    [Fact]
    public void Teleport_moves_to_the_flag_and_keeps_the_facing()
    {
        var (world, _) = World();
        var konoko = world.Player!;
        konoko.Controller.SetFacing(1.25f);
        world.Scripts.Execute("chr_teleport 0 7");
        Assert.Equal(new Vector3(-40, 0, 25), konoko.Position);
        Assert.Equal(1.25f, konoko.Facing, 5);
        world.Scripts.Execute("chr_teleport konoko 8");
        Assert.Equal(1, world.Log.MissingObjects["flag 8"]);
    }

    [Fact]
    public void Give_powerup_fills_the_players_inventory_over_the_cap()
    {
        var (world, _) = World();
        var inv = world.Player!.Inventory;
        world.Scripts.Execute("give_powerup ammo");
        world.Scripts.Execute("give_powerup hypo 9");
        world.Scripts.Execute("give_powerup lsi");
        world.Scripts.Execute("give_powerup shield");
        Assert.Equal((1, 9, true, Inventory.FullShield), (inv.Clips, inv.Hypos, inv.Lsi, inv.Shields));
        world.Scripts.Execute("give_powerup cell 2 1");   // character 1: the thug
        Assert.Equal(2, Get(world, "thug").Inventory.Cells);
        world.Scripts.Execute("give_powerup cookie");
        Assert.Equal(0, world.Log.Errors);
        world.Scripts.Execute("chr_givepowerup thug invis");
        Assert.Equal(Inventory.FullCloak, Get(world, "thug").Inventory.Cloaks);
    }

    [Fact]
    public void Inventory_reset_empties_spares_hypos_lsi_and_weapons()
    {
        var (world, _) = World();
        var dummy = Get(world, "dummy");
        Assert.Equal("pistol", dummy.Weapon?.Class.Name);
        dummy.Inventory.Give(PowerUpKind.Ammo, 3);
        dummy.Inventory.Give(PowerUpKind.Lsi, 1);
        world.Scripts.Execute("chr_inv_reset dummy");
        Assert.Null(dummy.Weapon);
        Assert.Equal((0, 0, false), (dummy.Inventory.Clips, dummy.Inventory.Hypos, dummy.Inventory.Lsi));
        world.Scripts.Execute("chr_giveweapon dummy rifle");
        Assert.Equal("rifle", dummy.Weapon?.Class.Name);
        Assert.True(dummy.Armed);
        world.Scripts.Execute("chr_giveweapon dummy w99");
        Assert.Equal(1, world.Log.MissingObjects["weapon w99"]);
    }

    [Fact]
    public void Flags_teams_and_queries()
    {
        var (world, log) = World("func void ask(void) { if (chr_has_lsi(0)) dprint(\"lsi\"); if (chr_is_player(konoko)) dprint(\"player\"); "
            + "if (chr_is_player(thug)) dprint(\"thug\"); if (chr_has_empty_weapon(dummy)) dprint(\"empty\"); }");
        var thug = Get(world, "thug");
        world.Scripts.Execute("chr_changeteam thug Konoko");
        world.Scripts.Execute("chr_invincible thug");
        world.Scripts.Execute("chr_unkillable thug 1");
        world.Scripts.Execute("chr_nocollision thug 1");
        world.Scripts.Execute("chr_lock_active thug");
        world.Scripts.Execute("ai2_active thug");
        Assert.Equal((Teams.Konoko, true, true, true), (thug.Team, thug.Invincible, thug.Unkillable, thug.NoCollision));
        world.Scripts.Execute("chr_changeteam thug SyndicateAccessory");
        Assert.Equal(Teams.SyndicateAccessory, thug.Team);
        world.Scripts.Execute("chr_invincible thug 0");
        Assert.False(thug.Invincible);

        world.Player!.Inventory.Lsi = true;
        world.Scripts.Execute("ask()");
        Assert.Equal(new[] { "lsi", "player" }, log);
        Get(world, "dummy").Arm(new Weapon(WeaponClasses.Pistol(), 0));   // empty, no spare clip
        world.Scripts.Execute("ask()");
        Assert.Equal(new[] { "lsi", "player", "lsi", "player", "empty" }, log);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Weapons_and_power_ups_spawn_at_a_flag()
    {
        var (world, _) = World();
        world.Scripts.Execute("weapon_spawn rifle 7");
        world.Scripts.Execute("powerup_spawn hypo 7");
        world.Scripts.Execute("powerup_spawn hypo 9");
        Assert.Equal(new[] { "rifle", "Hypo" }, world.Combat.Items.Select(i => i.Weapon?.Class.Name ?? i.PowerUp.ToString()));
        Assert.All(world.Combat.Items, i => Assert.Equal(new Vector3(-40, 0, 25), i.Position));
        Assert.Equal(1, world.Log.MissingObjects["flag 9"]);
    }

    [Fact]
    public void Lock_keys_lets_only_the_allowed_groups_through_and_mouse_look_stays_live()
    {
        var (world, _) = World();
        var all = new PlayerInput(1, 1, 0.5f, Walk: true, Sprint: true, Jump: true, Crouch: true, Punch: true, Kick: true,
            Fire: true, AltFire: true, Reload: true, Swap: true, DropWeapon: true, Aim: new AimRay(Vector3.Zero, Vector3.UnitZ),
            Use: true, Hypo: true);
        var lockKeys = world.InputLock;
        Assert.Equal(all, lockKeys.Filter(all));
        world.Scripts.Execute("lock_keys");
        Assert.Equal(KeyGroups.None, lockKeys.Allowed);
        Assert.Equal(new PlayerInput(0, 0, 0.5f, Aim: all.Aim, MouseTurn: true), lockKeys.Filter(all));   // look and aim pass
        world.Scripts.Execute("lock_keys keys_pause");
        world.Scripts.Execute("lock_keys keys_movement");
        Assert.Equal(KeyGroups.Pause | KeyGroups.Movement, lockKeys.Allowed);
        Assert.Equal(new PlayerInput(1, 1, 0.5f, Sprint: true, Aim: all.Aim), lockKeys.Filter(all));
        world.Scripts.Execute("lock_keys keys_action");
        world.Scripts.Execute("lock_keys keys_hypo");
        Assert.Equal((true, true, false), (lockKeys.Filter(all).Use, lockKeys.Filter(all).Hypo, lockKeys.Filter(all).Jump));
        world.Scripts.Execute("lock_keys keys_all");
        Assert.Equal(all, lockKeys.Filter(all));

        // The world filters the host's input before the brains think.
        world.Scripts.Execute("lock_keys");
        world.PlayerBrain.Input = all;
        world.Step();
        Assert.Equal(new PlayerInput(0, 0, 0.5f, Aim: all.Aim, MouseTurn: true), world.PlayerBrain.Input);
    }

    [Fact]
    public void With_the_movement_keys_locked_the_mouse_turns_her_with_the_standing_turns()
    {
        // R-MouseTurn: level 1's first lesson locks every key and waits for a standing turn made with the mouse.
        var (world, log) = World("func void lesson(void)\n{\nchr_wait_animtype 0 standing_turn_left standing_turn_right\ndprint(\"turned\")\n}");
        world.Scripts.Execute("lock_keys");
        world.Scripts.Execute("lesson");
        var konoko = world.Player!;
        float yaw = konoko.Facing + MathF.PI;   // the camera behind her
        for (int i = 0; i < 30; i++)
        {
            world.PlayerBrain.Input = new PlayerInput(1, 0, yaw);   // W is locked: she does not run
            world.Step();
        }
        Assert.Empty(log);
        for (int i = 0; i < 30; i++)
        {
            world.PlayerBrain.Input = new PlayerInput(0, 0, yaw + MathF.PI / 2);   // the mouse turns the camera 90° left
            world.Step();
        }
        Assert.Equal(new[] { "turned" }, log);
        Assert.Equal(Vector3.Zero, konoko.Position);
        Assert.Equal(MathF.PI / 2, konoko.Facing, 3);

        // With the keys free, mouse look only moves the camera (outside the combat stance).
        world.Scripts.Execute("lock_keys keys_all");
        for (int i = 0; i < 30; i++)
        {
            world.PlayerBrain.Input = new PlayerInput(0, 0, yaw + MathF.PI);
            world.Step();
        }
        Assert.Equal(MathF.PI / 2, konoko.Facing, 3);
    }

    [Fact]
    public void While_a_script_waits_for_her_animation_she_faces_the_camera_as_in_Oni()
    {
        // R-LessonControls: level 1's back-roll lesson waits for crouch_back, which only Oni's controls (she faces the
        // mouse heading; S and crouch is the back escape) can make; our free movement would turn her and roll forward.
        var world = LevelWorlds.Box("func void lesson(void)\n{\nchr_wait_animtype 0 crouch_back\ndprint(\"rolled\")\n}");
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        world.Start();
        var konoko = world.Player!;
        float yaw = konoko.Facing + MathF.PI;   // the camera behind her
        world.PlayerBrain.Input = new PlayerInput(-1, 0, yaw, Crouch: true);
        world.Step();
        Assert.Equal(T.CrouchForward, konoko.Controller.Animation.Type);   // no lesson: she turns and rolls toward S
        for (int i = 0; i < 80; i++)
        {
            world.PlayerBrain.Input = new PlayerInput(0, 0, yaw);
            world.Step();
        }
        world.Scripts.Execute("lesson");
        world.Step();
        float facing = konoko.Facing;
        world.PlayerBrain.Input = new PlayerInput(-1, 0, facing + MathF.PI, Crouch: true);
        world.Step();
        Assert.Equal(T.CrouchBack, konoko.Controller.Animation.Type);
        Assert.Equal(facing, konoko.Facing, 4);
        world.PlayerBrain.Input = new PlayerInput(0, 0, facing + MathF.PI);
        world.Step();
        Assert.Equal(new[] { "rolled" }, log);
    }

    [Fact]
    public void Input_0_blocks_look_too_until_input_1()
    {
        var (world, _) = World();
        var lockKeys = world.InputLock;
        lockKeys.Filter(new PlayerInput(0, 0, 0.75f));
        world.Scripts.Execute("input 0");
        Assert.Equal(new PlayerInput(0, 0, 0.75f), lockKeys.Filter(new PlayerInput(1, 0, 2f, Punch: true)));   // the yaw stays
        world.Scripts.Execute("input 1");
        Assert.Equal(new PlayerInput(1, 0, 2f, Punch: true), lockKeys.Filter(new PlayerInput(1, 0, 2f, Punch: true)));
    }

    [Fact]
    public void Force_holster_puts_the_weapon_away_until_released()
    {
        var (world, _) = World();
        var dummy = Get(world, "dummy");
        world.Scripts.Execute("chr_forceholster dummy 1");
        Assert.Equal((true, true, false), (dummy.HolsterForced, dummy.Holstered, dummy.Armed));
        dummy.Brain = new DelegateBrain((_, _) => new CombatIntent(MovementIntent.None, Holster: true));
        world.Step();
        world.Step();
        Assert.True(dummy.Holstered);   // a draw is refused
        dummy.Brain = IdleBrain.Instance;
        world.Scripts.Execute("chr_forceholster dummy 0 1");
        Assert.Equal((false, true), (dummy.HolsterForced, dummy.Armed));
    }
    [Fact]
    public void The_players_own_draw_key_ends_a_script_force_holster()
    {
        // Playtest d8: manplant forces the player's holster at its start (before she has a weapon) and never lets go; a
        // weapon she picked up and put away would never come out again (R-PlayerDraw). An AI stays held (the test above).
        var (world, _) = World();
        var player = world.Player!;
        world.Scripts.Execute("chr_forceholster 0 1");
        world.Scripts.Execute("chr_giveweapon 0 pistol");
        void Press(int ticks)
        {
            world.PlayerBrain.Input = new PlayerInput(0, 0, 0, Swap: true);
            world.Step();
            world.PlayerBrain.Input = new PlayerInput(0, 0, 0);
            for (int i = 0; i < ticks; i++) world.Step();
        }
        if (player.Armed) Press(90);   // the weapon came drawn: put it away
        Assert.True(player.Holstered);
        Press(90);
        Assert.True(player.Armed, "her draw key should bring the weapon out");
        Assert.False(player.HolsterForced);
    }
    [Fact]
    public void A_pickup_made_just_before_a_lesson_waits_for_it_still_counts()
    {
        // Playtest d8: level 1's pistol lesson spawns the pistol and waits about a second before it waits for the pickup;
        // a player who took it in that second left the lesson waiting for ever (R-WaitPickup).
        var (world, log) = World(CombatDriver.KonokoArmed, "func void lesson(void)\n{\nsleep 100\nchr_wait_animtype 0 Pickup_Pistol Pickup_Pistol_Mid\ndprint(\"taken\")\n}",
            "func void late(void)\n{\nsleep 400\nchr_wait_animtype 0 Pickup_Pistol Pickup_Pistol_Mid\ndprint(\"late\")\n}");
        world.Scripts.Execute("chr_teleport 0 7");
        world.Scripts.Execute("weapon_spawn pistol 7");
        world.Scripts.Execute("fork lesson");
        world.Scripts.Execute("fork late");
        for (int i = 0; i < 5; i++) world.Step();   // the pistol lands
        world.PlayerBrain.Input = new PlayerInput(0, 0, 0, Swap: true);
        world.Step();
        world.PlayerBrain.Input = new PlayerInput(0, 0, 0);
        for (int i = 0; i < 90; i++) world.Step();
        Assert.True(world.Player!.Weapon is not null, "she should have taken the pistol");
        Assert.NotEqual(AnimationType.PickupPistol, world.Player.Controller.Animation.Type);   // the pickup is over before the wait
        for (int i = 0; i < 30; i++) world.Step();
        Assert.Contains("taken", log);
        for (int i = 0; i < 400; i++) world.Step();
        Assert.DoesNotContain("late", log);   // long after, a pickup no longer counts
    }

    [Fact]
    public void An_object_pickup_made_before_a_lesson_waits_for_one_does_not_count()
    {
        // Fix round 1: a Pickup_Object wait names no item (level 1's ammo, cell and hypo hints); an ammo clip taken a moment
        // before must not answer it. Only the pistol and rifle pickups get R-WaitPickup's grace.
        var (world, log) = World(CombatDriver.KonokoArmed,
            "func void hint(void)\n{\nsleep 100\nchr_wait_animtype 0 Pickup_Object Pickup_Object_Mid\ndprint(\"picked\")\n}");
        world.Scripts.Execute("chr_teleport 0 7");
        world.Scripts.Execute("powerup_spawn ammo 7");
        world.Scripts.Execute("fork hint");
        for (int i = 0; i < 5; i++) world.Step();
        world.PlayerBrain.Input = new PlayerInput(0, 0, 0, Swap: true);
        world.Step();
        world.PlayerBrain.Input = new PlayerInput(0, 0, 0);
        for (int i = 0; i < 90; i++) world.Step();
        Assert.Equal(AnimationType.PickupObject, world.Player!.LastPickupType);
        for (int i = 0; i < 60; i++) world.Step();
        Assert.DoesNotContain("picked", log);
    }

    [Fact]
    public void The_weapon_dial_a_script_hid_comes_back_once_she_carries_a_weapon()
    {
        // Playtest d8: level 1's training hides the weapon dial until its pistol lesson; a stalled lesson kept it hidden
        // for the rest of the level (R-WeaponDial).
        var (world, _) = World();
        world.Scripts.Execute("ui_show_element left 0");
        world.Scripts.Execute("ui_show_element right 0");
        world.Step();
        Assert.False(world.Text.UiShown["left"]);
        world.Scripts.Execute("chr_giveweapon 0 pistol");
        world.Step();
        Assert.True(world.Text.UiShown["left"]);
        Assert.False(world.Text.UiShown["right"]);   // the health dial is the script's own
    }
}
