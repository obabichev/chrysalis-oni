using System.Numerics;
using System.Reflection;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using B = OniNextgen.Formats.Templates.CombatBehavior;
using P = OniNextgen.Formats.Templates.PathPointType;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Task 7 of the mid-level saves plan: brains, AI memory, melee, guns, bosses, dodges, routes, followers and tokens survive a
/// save at the tick they matter, and the restored world steps as the original does (spec §8.4). Each test brings its state about
/// as the owner's own tests do and asserts it is live at the save.
/// </summary>
public class AiStateTests
{
    private static Func<LevelWorld> Fresh(LevelWorld world, Func<BoxCollisionWorld>? collision = null) =>
        () => LevelWorlds.World(world.Data, world.Options, collision?.Invoke() ?? BoxCollisionWorld.Flat());

    private static Func<LevelWorld> FreshNav(LevelWorld world) => Fresh(world, () => NavWorlds.FreshCollision(world));

    private static LevelWorld Restored(LevelWorld world, Func<LevelWorld>? fresh = null)
    {
        var twin = (fresh ?? Fresh(world))();
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        return twin;
    }

    private static ScriptedBrain BrainOf(LevelWorld world, string name) => (ScriptedBrain)world.Characters.Find(BslValue.Of(name))!.Brain;

    /// <summary>A private field of an owner, for the state no property shows.</summary>
    private static TValue Field<TValue>(object owner, string name)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var field = owner.GetType().GetField(name, Any) ?? owner.GetType().GetField($"<{name}>P", Any)   // a primary constructor's parameter
                    ?? throw new InvalidOperationException($"{owner.GetType().Name} has no field {name}");
        return (TValue)field.GetValue(owner)!;
    }

    // ---- Melee ----

    [Fact]
    public void A_melee_fight_runs_on_blow_for_blow()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 20));
        var fresh = Fresh(world);
        for (int window = 0; window < 3; window++)
        {
            // Mid-technique, its token held: the choice, the move and the roll are all in flight.
            AiFights.RunUntil(world, () => brain.Melee.Current is not null && world.Combat.MeleeTokens.Holds(guard) && world.Tick % 7 == window);
            Assert.True(brain.HandToHand);
            TwinRun.CheckNow(world, fresh, ticks: 600);
        }
        Assert.True(world.Tick >= 1800);
        Assert.True(world.Player!.LastStruck > 0, "not one blow landed in 1800 ticks");
    }

    [Fact]
    public void A_technique_comes_back_as_the_kit_s_own_object_at_its_move()
    {
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 20));
        AiFights.RunUntil(world, () => brain.Melee.Current is not null && brain.Melee.MoveIndex > 0, 900);
        var twin = BrainOf(Restored(world), "guard");
        Assert.Contains(twin.Melee.Current!, twin.Melee.Kit!.Actions.Concat(twin.Melee.Kit.Reactions).Concat(twin.Melee.Kit.Spacing));
        Assert.Equal((brain.Melee.Current!.Index, brain.Melee.Current.List, brain.Melee.MoveIndex), (twin.Melee.Current!.Index, twin.Melee.Current.List, twin.Melee.MoveIndex));
    }

    [Fact]
    public void Attack_tokens_are_held_by_the_same_attackers_after_a_load()
    {
        var world = LevelWorlds.World(MeleeSamples.Gang(3));
        world.Start();
        var her = world.Player!;
        var tokens = world.Combat.MeleeTokens;
        AiFights.RunUntil(world, () => tokens.Attackers(her) == 3 && tokens.Holders(her).Count == 2);
        var twin = Restored(world);
        var theirs = twin.Combat.MeleeTokens;
        var twinHer = twin.Player!;
        Assert.Equal(tokens.Members(her).Select(f => f.Id), theirs.Members(twinHer).Select(f => f.Id));
        Assert.Equal(tokens.Holders(her).Select(f => f.Id), theirs.Holders(twinHer).Select(f => f.Id));
        foreach (var f in tokens.Members(her))
        {
            var mine = twin.Combat.Fighters.Single(x => x.Id == f.Id);
            Assert.Equal(tokens.ExpiresAt(f), theirs.ExpiresAt(mine));
            Assert.Same(twinHer, theirs.TargetOf(mine));
            Assert.Contains(mine, theirs.Members(twinHer));
        }
        TwinRun.CheckNow(world, Fresh(world), ticks: 600);
    }

    [Fact]
    public void A_guard_on_the_floor_gets_up_by_its_sparring_body_on_the_same_tick()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 500), forced: false);
        world.Player!.Controller.Teleport(new Vector3(-900, 0, -900));
        guard.Controller.TryStart(T.KnockdownHead, force: true);
        AiFights.RunUntil(world, () => Field<int>(Field<SparringBrain>(brain, "_fight"), "_getUpAt") >= 0, 300);
        var (mine, twin) = (Field<SparringBrain>(brain, "_fight"), Field<SparringBrain>(BrainOf(Restored(world), "guard"), "_fight"));
        Assert.Equal(Field<int>(mine, "_getUpAt"), Field<int>(twin, "_getUpAt"));
        TwinRun.CheckNow(world, Fresh(world), ticks: 300);
    }

    // ---- Guns ----

    [Fact]
    public void A_gunfight_runs_on_shot_for_shot()
    {
        var (world, guard, brain) = AiFights.Gunman(CombatChoiceTests.StandAndFire, new Vector3(0, 0, 100));
        var fresh = Fresh(world);
        AiFights.RunUntil(world, () => brain.ShotsFired > 0, 900);
        for (int window = 0; window < 3; window++)
        {
            int before = brain.ShotsFired;
            Assert.Equal(CombatMode.Shoot, brain.FightMode);
            TwinRun.CheckNow(world, fresh, ticks: 300);
            Assert.True(brain.ShotsFired > before, $"window {window}: no shot in 300 ticks");
        }
        Assert.True(guard.Weapon!.ShotsFired >= 3);
    }

    [Fact]
    public void The_three_gun_bodies_still_share_one_generator()
    {
        var (world, _, brain) = AiFights.Gunman(CombatChoiceTests.StandAndFire, new Vector3(0, 0, 100));
        AiFights.RunUntil(world, () => brain.Gun.Pulls > 1, 900);
        var mine = (SimRandom)Field<Random>(brain, "_gunRandom");
        var unused = new SimRandom(brain.Ai.Profile.Seed ^ ScriptedBrain.GunSeedSalt);
        Assert.False(mine.SeedArray.SequenceEqual(unused.SeedArray) && mine.Inext == unused.Inext, "the generator has not moved");
        var twin = Restored(world);
        var theirs = BrainOf(twin, "guard");
        var shared = Field<Random>(theirs, "_gunRandom");
        Assert.Same(shared, Field<Random>(theirs.Gun, "_random"));
        Assert.Same(shared, Field<Random>(theirs.Search, "random"));
        Assert.Same(shared, Field<Random>(theirs.Dodge, "random"));
        Assert.NotSame(shared, Field<Random>(theirs.Boss, "random"));
        Assert.NotSame(shared, theirs.Ai.Random);
        Assert.Equal(((SimRandom)shared).Inext, mine.Inext);
        Assert.Equal(((SimRandom)shared).SeedArray, mine.SeedArray);
        Assert.Empty(DeepCompare.Diff(world, twin, world.GhostsNow()));
    }

    private static readonly CombatProfile NoSwitch = CombatProfile.BuiltIn with { MeleeOverride = MeleeOverride.None };

    private static FighterSetup Chances(int goForGun, int runPickup = 0) =>
        CombatDriver.KonokoArmed with { Ai = OnccAi.Default with { GoForGunChance = goForGun, RunPickupChance = runPickup } };

    [Fact]
    public void A_gun_claim_on_an_item_keeps_it_claimed()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: NoSwitch, setup: Chances(100), particles: WeaponClasses.Library(), armory: WeaponClasses.Armory());
        world.Scripts.Execute("ai2_passive guard 1");
        var gun = world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), 10), new Vector3(40, 2, 100));
        AiFights.RunUntil(world, () => gun.Landed, 120);
        world.Scripts.Execute("ai2_passive guard 0");
        AiFights.Run(world, 10);
        Assert.Same(gun, brain.Search.Item);
        Assert.Same(guard, world.Brains.GunClaims[gun]);
        Assert.StartsWith("get gun pistol#", brain.Activity);
        var twin = Restored(world);
        var theirs = BrainOf(twin, "guard");
        var theirGun = twin.Combat.Items.Single(i => i.Id == gun.Id);
        Assert.Same(theirGun, theirs.Search.Item);
        Assert.Same(theirs.Character.Fighter, twin.Brains.GunClaims[theirGun]);
        Assert.Equal(brain.Search.Rolled, theirs.Search.Rolled);
        Assert.Equal(brain.Search.Since, theirs.Search.Since);
        Assert.NotNull(brain.Errand);
        Assert.Equal(brain.Errand!.Path.Name, theirs.Errand!.Path.Name);
        TwinRun.CheckNow(world, Fresh(world), ticks: 600);
        Assert.True(guard.Armed);   // the run ended with the gun in hand, in both worlds by the bytes
    }

    [Fact]
    public void A_gunner_at_a_fire_point_keeps_its_aim_and_spread()
    {
        var path = PathFollowerTests.Path("p", 1, new PathPoint(P.FaceToFlagAndFire, Flag: 1, Frames: 600, Angle: 10), new PathPoint(P.Pause, Frames: 100000));
        var placement = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Scripts = CharacterScripts.None };
        var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn walker\n}\n" }, placements: new[] { LevelWorlds.Player(), placement },
            objects: LevelWorlds.Objects(flags: new[] { PathFollowerTests.Flag(1, 200, 50, facing: 90) }), characters: PathFollowerTests.Paths(path),
            setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.KonokoArmed },
            particles: WeaponClasses.Library(), armory: WeaponClasses.Armory());
        var world = LevelWorlds.World(data);
        world.Start();
        var brain = BrainOf(world, "walker");
        var self = brain.Character.Fighter;
        var pistol = WeaponClasses.Pistol();
        self.Arm(new Weapon(pistol, pistol.Data.MaxShots, true));
        Assert.True(world.Scripts.Execute("ai2_dopath walker p").Ok);
        AiFights.RunUntil(world, () => brain.Current?.Firing is not null && self.Weapon!.ShotsFired > 0, 300);
        var firing = brain.Current!.Firing!.Value;
        Assert.Equal(10, firing.Spread);
        Assert.NotEqual(0, Field<float>(brain, "_flagAngle"));   // a pull's angle is live
        var theirs = BrainOf(Restored(world), "walker");
        Assert.Equal(firing, theirs.Current!.Firing!.Value);
        Assert.Equal(Field<float>(brain, "_flagAngle"), Field<float>(theirs, "_flagAngle"));
        Assert.Equal(Field<bool>(brain, "_flagPull"), Field<bool>(theirs, "_flagPull"));
        int shots = self.Weapon!.ShotsFired;
        TwinRun.CheckNow(world, Fresh(world), ticks: 200);
        Assert.True(self.Weapon.ShotsFired > shots, "the next shot was to agree");
    }

    [Fact]
    public void A_gunman_blocked_by_a_friend_steps_aside_on_the_same_tick()
    {
        var (world, guard, brain) = AiFights.Gunman(CombatChoiceTests.StandAndFire, new Vector3(0, 0, 100));
        world.Player!.Controller.Teleport(Vector3.Zero);
        var pal = world.Characters.Find(BslValue.Of("pal"))!.Fighter;
        pal.Team = guard.Team;
        AiFights.Run(world, 3);   // the friend comes into its line once its fight has begun, so the block has a clock of its own
        pal.Controller.Teleport(new Vector3(1, 0, 50));   // a little on its right: it steps the other way, not the side a new brain starts with
        AiFights.RunUntil(world, () => Field<int>(brain, "_friendBlockSince") > 0 && Field<int>(brain, "_friendBlockSeen") == world.Tick - 1
                                       && world.Tick - Field<int>(brain, "_friendBlockSince") > ScriptedBrain.FriendSidestepAfter + 5, 300);
        Assert.True(guard.Position.X != 0, "it was to be stepping aside at the save");
        Assert.Equal(-1, Field<int>(brain, "_sidestepSide"));
        var theirs = BrainOf(Restored(world), "guard");
        Assert.Equal(Field<int>(brain, "_friendBlockSince"), Field<int>(theirs, "_friendBlockSince"));
        Assert.Equal(Field<int>(brain, "_friendBlockSeen"), Field<int>(theirs, "_friendBlockSeen"));
        Assert.Equal(Field<int>(brain, "_sidestepSide"), Field<int>(theirs, "_sidestepSide"));
        TwinRun.CheckNow(world, Fresh(world), ticks: ScriptedBrain.FriendSidestepTicks * 3);
        Assert.True(brain.ShotsFired > 0, "it was to step aside and fire within the window");
    }

    [Fact]
    public void A_shoot_back_and_a_dodge_go_on_after_a_load()
    {
        var (world, _, brain) = AiFights.Gunman(CombatChoiceTests.StandAndFire, new Vector3(0, 0, 100));
        AiFights.RunUntil(world, () => brain.FightMode == CombatMode.Shoot, 60);
        var her = world.Player!;
        brain.Dodge.StartShootBack(her, world.Tick);
        Assert.Same(her, brain.Dodge.ShootBackAt(world.Tick));
        var twin = Restored(world);
        Assert.Same(twin.Player, BrainOf(twin, "guard").Dodge.ShootBackAt(world.Tick));
        Assert.Null(BrainOf(twin, "guard").Dodge.ShootBackAt(world.Tick + FireDodge.ShootBackTicks));
        TwinRun.CheckNow(world, Fresh(world), ticks: 200);
    }

    [Fact]
    public void A_charge_on_its_detour_stays_on_it()
    {
        var (boxes, nav) = ScriptedBrainTests.Ledge();
        var charge = CombatChoiceTests.Profile(B.FiringCharge, B.FiringCharge, B.FiringCharge, B.FiringCharge, B.FiringCharge);
        var (world, _, brain) = AiFights.Gunman(charge, new Vector3(0, 0, 44), collision: boxes, navigation: nav);
        world.Player!.Controller.Teleport(new Vector3(0, -40, 10));
        for (int i = 0; i < 300 && !Field<bool>(brain, "_chargeDetour"); i++)
        {
            brain.Gun.ChargeStop = GunAi.ChargeMin;
            world.Step();
        }
        Assert.True(Field<bool>(brain, "_chargeDetour"), $"no detour: {brain.Activity}");
        var fresh = Fresh(world, () => ScriptedBrainTests.Ledge().Boxes);
        Assert.True(Field<bool>(BrainOf(Restored(world, fresh), "guard"), "_chargeDetour"));
        TwinRun.CheckNow(world, fresh, ticks: 200);
    }

    [Fact]
    public void A_retreat_keeps_where_it_began_and_where_it_goes()
    {
        var civilian = CombatChoiceTests.Profile(B.Stare, B.Stare, B.Stare, B.Stare, B.Stare, noGun: NoGunBehavior.Retreat);
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), combat: civilian, setup: Chances(0), particles: WeaponClasses.Library(), armory: WeaponClasses.Armory());
        var her = world.Player!;
        for (int i = 0; i < 600 && Field<Vector3?>(brain, "_retreatTo") is null; i++)
        {
            her.Controller.Teleport(guard.Position - new Vector3(0, 0, 30));
            if (i % 60 == 0) brain.Ai.Force(her);
            world.Step();
        }
        Assert.NotNull(Field<Vector3?>(brain, "_retreatTo"));
        Assert.NotNull(Field<Vector3?>(brain, "_retreatFrom"));
        var theirs = BrainOf(Restored(world), "guard");
        Assert.Equal(Field<Vector3?>(brain, "_retreatTo"), Field<Vector3?>(theirs, "_retreatTo"));
        Assert.Equal(Field<Vector3?>(brain, "_retreatFrom"), Field<Vector3?>(theirs, "_retreatFrom"));
        Assert.Equal(brain.Errand?.Path.Name, theirs.Errand?.Path.Name);
        TwinRun.CheckNow(world, Fresh(world), ticks: 200);
    }

    // ---- Bosses ----

    private static FighterSetup Boss(params MoveAnimation[] moves) =>
        CombatDriver.Konoko with { Moves = new MovementSet(MoveAnimations.KonokoAnimations().Concat(CombatAnimations.KonokoCombat()).Concat(moves)) };

    private static readonly CombatProfile Fireballer = CombatChoiceTests.Profile(B.SuperNinjaFireball, B.SuperNinjaFireball, B.SuperNinjaFireball, B.SuperNinjaFireball, B.SuperNinjaFireball);
    private static readonly CombatProfile Teleporter = CombatChoiceTests.Profile(B.SuperNinjaAdvance, B.SuperNinjaAdvance, B.SuperNinjaAdvance, B.SuperNinjaAdvance, B.SuperNinjaAdvance);

    /// <summary>The tick the watched animation ends, in the world and in its restored twin stepping together: the same one.</summary>
    private static void FinishesTogether(LevelWorld world, Fighter boss, T type, int limit, Func<LevelWorld> fresh)
    {
        Assert.Equal(type, boss.Controller.Animation.Type);
        var twin = Restored(world, fresh);
        var theirs = twin.Combat.Fighters.Single(f => f.Id == boss.Id);
        int ended = -1;
        for (int i = 0; i < limit; i++)
        {
            world.Step();
            twin.Step();
            Assert.Equal(boss.Controller.Animation.Type, theirs.Controller.Animation.Type);
            Assert.Equal(world.StateHash(), twin.StateHash());
            if (boss.Controller.Animation.Type != type)
            {
                ended = i;
                break;
            }
        }
        Assert.True(ended > 0, $"the move did not end in {limit} ticks");
    }

    [Fact]
    public void A_boss_move_in_progress_finishes_on_the_same_tick()
    {
        var fireball = Boss(CombatAnimations.Anim("NINCOMfireball", T.NinjaFireball, S.Standing, S.Standing, 60));
        var (world, boss, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: Fireballer, setup: fireball);
        AiFights.RunUntil(world, () => brain.Boss.Fireballs == 1 && boss.Controller.Animation.Type == T.NinjaFireball && boss.Controller.Animation.FrameCount > 0, 200);
        AiFights.Run(world, 10);
        FinishesTogether(world, boss, T.NinjaFireball, 200, Fresh(world));
        Assert.Equal(1, brain.Boss.Fireballs);
    }

    [Fact]
    public void A_boss_teleport_lands_where_it_would_have_on_the_same_tick()
    {
        var teleport = Boss(CombatAnimations.Anim("NINCOMteleport_in", T.TeleportIn, S.Standing, S.Standing, 40), CombatAnimations.Anim("NINCOMteleport_out", T.TeleportOut, S.Standing, S.Standing, 40));
        var (world, boss, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: Teleporter, setup: teleport);
        AiFights.RunUntil(world, () => brain.Boss.Teleports == 1 && boss.Controller.Animation.Type == T.TeleportIn, 200);
        AiFights.Run(world, 5);
        Assert.Equal("teleport", brain.Boss.Activity);
        var fresh = Fresh(world);
        TwinRun.CheckNow(world, fresh, ticks: 120);   // in, the landing's roll on the boss's own generator, out
        Assert.True(Vector2.Distance(boss.Ground, new Vector2(0, 100)) > 1, "it was to land elsewhere");
    }

    [Fact]
    public void A_boss_healing_keeps_its_clock_and_its_count()
    {
        var powerup = Boss(CombatAnimations.Anim("BARABpowerup", T.Powerup, S.Standing, S.Standing, 40));
        var (world, boss, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: Fireballer, setup: powerup);
        boss.SetHealth(boss.MaxHealth / 2);
        boss.LastStruck = world.Tick - BossMoves.HealQuietTicks;
        AiFights.RunUntil(world, () => brain.Boss.Powerups == 1, 60);
        Assert.Equal(T.Powerup, boss.Controller.Animation.Type);
        var theirs = BrainOf(Restored(world), "guard").Boss;
        Assert.Equal(brain.Boss.Powerups, theirs.Powerups);
        Assert.Equal(Field<int>(brain.Boss, "_healAt"), Field<int>(theirs, "_healAt"));
        Assert.Equal(Field<int>(brain.Boss, "_moveAt"), Field<int>(theirs, "_moveAt"));
        int health = boss.Health;
        TwinRun.CheckNow(world, Fresh(world), ticks: Fighter.HypoTicks * 3);
        Assert.True(boss.Health > health, "healing was to go on");
        // Ended: its clock now runs to the next one.
        boss.SetHealth(boss.MaxHealth - 1);
        AiFights.RunUntil(world, () => Field<int>(brain.Boss, "_healAt") > world.Tick, Fighter.HypoTicks * 3);
        Assert.Equal(Field<int>(brain.Boss, "_healAt"), Field<int>(BrainOf(Restored(world), "guard").Boss, "_healAt"));
        TwinRun.CheckNow(world, Fresh(world), ticks: 30);
    }

    // ---- Followers and routes ----

    private static readonly FlagObject Beyond = PathFollowerTests.Flag(1, 88, 6);

    private static LevelWorld DoorHall(PatrolPath path, CharacterPlacement? also = null)
    {
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = new Vector3(8, 0, 6), Scripts = CharacterScripts.None, Job = CharacterJob.Patrol, PatrolId = path.PatrolId };
        return NavWorlds.World(NavWorlds.FromMap(4,
                "............D............",
                "............D............",
                "............D............",
                "............D............"), new Vector3(-400, 0, -400),
            also is null ? new[] { walker } : new[] { walker, also }, new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 12) },
            flags: new[] { Beyond }, characters: PathFollowerTests.Paths(path), doorHalfWidth: 8);
    }

    [Fact]
    public void A_patrol_on_a_route_through_a_door_runs_on()
    {
        var path = PathFollowerTests.Path("p", 5, new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.Pause, Frames: 100000));
        var world = DoorHall(path);
        var brain = BrainOf(world, "walker");
        var fresh = FreshNav(world);
        AiFights.RunUntil(world, () => brain.Current?.Nav?.State == NavMoveState.WaitingForDoor, 600);
        var mover = brain.Current!.Nav!;
        Assert.NotNull(mover.Route);
        Assert.Equal(2, mover.Route!.Legs.Count);
        Assert.NotNull(mover.WaitingFor);
        Assert.Same(path.Name, brain.Current.Path.Name);
        Assert.True(brain.OnJob);

        var twin = Restored(world, fresh);
        var theirs = BrainOf(twin, "walker").Current!.Nav!;
        Assert.Same(twin.Doors.All[0], theirs.WaitingFor);
        Assert.Equal(mover.Route.Legs, theirs.Route!.Legs);
        Assert.Equal(mover.Waypoints, theirs.Waypoints);
        Assert.Equal((mover.Leg, mover.Waypoint, mover.Plans, mover.State), (theirs.Leg, theirs.Waypoint, theirs.Plans, theirs.State));
        TwinRun.CheckNow(world, fresh, ticks: 600);
        Assert.Equal(1, brain.Current.Index);   // through the door and on, in both worlds by the bytes
        Assert.True(Vector2.Distance(brain.Character.Fighter.Ground, new Vector2(88, 6)) <= PathFollower.ArriveDistance + 2);
    }

    [Fact]
    public void A_nav_section_keeps_hints_stamps_lets_and_plans()
    {
        var path = PathFollowerTests.Path("p", 5, new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.Pause, Frames: 100000));
        var world = DoorHall(path);
        var brain = BrainOf(world, "walker");
        var self = brain.Character.Fighter;
        AiFights.RunUntil(world, () => world.Nav.Stamped.Count > 0 && world.Nav.PlansOf(self) > 0, 200);
        Assert.True(world.Scripts.Execute("door_lock 1").Ok);   // bumps the version, and the rooms' versions and the door's let
        Assert.True(world.Nav.Version > 0);
        var twin = Restored(world, FreshNav(world));
        var theirs = twin.Nav;
        Assert.Equal(world.Nav.Version, theirs.Version);
        Assert.Equal(world.Nav.BudgetLeft, theirs.BudgetLeft);
        Assert.Equal(world.Nav.Stamped, theirs.Stamped);
        Assert.Equal(world.Nav.ChangedRooms, theirs.ChangedRooms);
        Assert.Equal(world.Nav.RoomVersion(0), theirs.RoomVersion(0));
        Assert.Equal(world.Nav.PlansOf(self), theirs.PlansOf(twin.Combat.Fighters.Single(f => f.Id == self.Id)));
        Assert.Empty(DeepCompare.Diff(world, twin, world.GhostsNow()));
        TwinRun.CheckNow(world, FreshNav(world), ticks: 300);
    }

    [Fact]
    public void A_hidden_piece_s_patched_grid_is_rebuilt_on_load()
    {
        var nav = NavWorlds.FromMap(4, "......#......", "......#......", "......#......", "......#......", "......#......");
        var piece = new LevelPiece(new PieceKey(PieceKind.Group, 7), new[] { 100 }, 7, true);
        var world = NavWorlds.World(nav, new Vector3(4, 0, 8), pieces: new[] { (piece, new Box(new Vector3(23, 0, 0), new Vector3(25, 30, 16))) });
        Assert.NotEmpty(world.Nav.Footprints);
        Assert.Null(world.Nav.GridFor(0));
        Assert.True(world.Scripts.Execute("env_show 7 0").Ok);
        world.Step();
        var patched = world.Nav.GridFor(0);
        Assert.NotNull(patched);
        var twin = Restored(world, FreshNav(world));
        Assert.Equal(patched!.Cells, twin.Nav.GridFor(0)!.Cells);
        Assert.Equal(world.Nav.Version, twin.Nav.Version);
        TwinRun.CheckNow(world, FreshNav(world), ticks: 40);
        // Shown again: the twin must see a change from the state it was given, not from the constructor's.
        Assert.True(world.Scripts.Execute("env_show 7 1").Ok);
        world.Step();
        Assert.Null(world.Nav.GridFor(0));
        TwinRun.CheckNow(world, FreshNav(world), ticks: 40);
    }

    [Fact]
    public void A_pursuit_errand_keeps_its_moved_goal_and_its_route()
    {
        var guard = SpawnTests.Placement(2, "guard") with { Position = new Vector3(8, 0, 6), Scripts = CharacterScripts.None };
        var world = NavWorlds.World(NavWorlds.FromMap(4,
                "............D............",
                "............D............",
                "............D............",
                "............D............"), new Vector3(88, 0, 8), new[] { guard },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 8), yaw: 90) });
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        var brain = BrainOf(world, "guard");
        brain.Ai.Hear(AiBrainTests.Heard(AiSoundType.Gunshot, world.Player!), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Ai.Mode));
        AiFights.RunUntil(world, () => brain.Errand?.Nav?.Route is not null, 60);
        Assert.Equal(ScriptedBrain.PursuitPath, brain.Errand!.Path.Name);
        Assert.NotNull(Field<Vector3?>(brain, "_errandTo"));
        var theirs = BrainOf(Restored(world, FreshNav(world)), "guard");
        Assert.Equal(brain.Errand.Path.Points, theirs.Errand!.Path.Points);
        Assert.Equal(Field<Vector3?>(brain, "_errandTo"), Field<Vector3?>(theirs, "_errandTo"));
        Assert.Equal(brain.Errand.Nav!.Ignore?.Id, theirs.Errand!.Nav!.Ignore?.Id);
        TwinRun.CheckNow(world, FreshNav(world), ticks: 300);
    }

    [Fact]
    public void A_follower_keeps_its_route_to_its_leader()
    {
        var pal = SpawnTests.Placement(2, "pal", team: CharacterTeam.Konoko) with { Position = new Vector3(8, 0, 6), Scripts = CharacterScripts.None };
        var world = NavWorlds.World(NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 60), 4).ToArray()), new Vector3(200, 0, 6), new[] { pal });
        var brain = BrainOf(world, "pal");
        Assert.True(world.Scripts.Execute("ai2_followme pal").Ok);
        AiFights.RunUntil(world, () => Field<PathFollower?>(brain, "_lead")?.Nav?.Route is not null, 60);
        var theirs = BrainOf(Restored(world, FreshNav(world)), "pal");
        var lead = Field<PathFollower>(theirs, "_lead");
        Assert.Equal(Field<PathFollower>(brain, "_lead").Index, lead.Index);
        Assert.Equal(Field<Vector3>(brain, "_leadTo"), Field<Vector3>(theirs, "_leadTo"));
        Assert.Equal(theirs.Character.Fighter.World.Fighters.Single(f => f.Id == brain.Leader!.Id), theirs.Leader);
        TwinRun.CheckNow(world, FreshNav(world), input: (w) => new PlayerInput { Right = w.Tick % 200 < 100 ? 1 : -1 }, ticks: 300);
    }

    [Fact]
    public void A_following_made_the_job_is_kept_as_the_job()
    {
        var pal = SpawnTests.Placement(2, "pal", team: CharacterTeam.Konoko) with { Position = new Vector3(8, 0, 6), Scripts = CharacterScripts.None };
        var world = NavWorlds.World(NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 60), 4).ToArray()), new Vector3(200, 0, 6), new[] { pal });
        var brain = BrainOf(world, "pal");
        Assert.True(world.Scripts.Execute("ai2_followme pal").Ok);
        Assert.True(world.Scripts.Execute("ai2_setjobstate pal").Ok);
        AiFights.Run(world, 5);
        Assert.Same(world.Player, Field<Fighter?>(brain, "_jobLeader"));
        var twin = Restored(world, FreshNav(world));
        Assert.Same(twin.Player, Field<Fighter?>(BrainOf(twin, "pal"), "_jobLeader"));
        Assert.Null(BrainOf(twin, "pal").Job);
        TwinRun.CheckNow(world, FreshNav(world), ticks: 100);
    }

    [Fact]
    public void A_task_a_path_waits_on_is_the_same_task_after_a_load()
    {
        var path = PathFollowerTests.Path("p", 1, new PathPoint(P.WaitScript, Value: 1), new PathPoint(P.Pause, Frames: 100000));
        var (world, walker, log) = PathFollowerTests.World(Array.Empty<FlagObject>(), new[] { path },
            "func void patrolscript0001(string who)\n{\ndprint(who)\nsleep 40\ndprint(\"done\")\n}\n");
        Assert.True(world.Scripts.Execute("ai2_dopath walker p").Ok);
        AiFights.Run(world, 5);
        var brain = (ScriptedBrain)walker.Brain;
        var task = Field<ScriptTask?>(brain.Current!, "_task");
        Assert.True(task is { Alive: true });
        Assert.Equal(new[] { "walker" }, log);
        var fresh = () =>
        {
            var w = LevelWorlds.World(world.Data, world.Options, BoxCollisionWorld.Flat());
            w.DebugPrinted += _ => { };
            return w;
        };
        var twin = Restored(world, fresh);
        var theirs = Field<ScriptTask?>(BrainOf(twin, "walker").Current!, "_task");
        Assert.NotNull(theirs);
        Assert.True(theirs!.Alive);
        Assert.Same(twin.Scripts.TaskById(task!.Id), theirs);
        Assert.Equal(0, BrainOf(twin, "walker").Current!.Index);
        TwinRun.CheckNow(world, fresh, ticks: 100);
        Assert.Equal(1, brain.Current!.Index);   // it went on when the task ended, in both worlds by the bytes
        Assert.Equal(new[] { "walker", "done" }, log);
    }

    [Fact]
    public void A_task_a_path_waited_on_that_just_ended_reads_as_gone()
    {
        // The task dies in the Scripts phase after the think: for one tick boundary the follower holds a dead task.
        var path = PathFollowerTests.Path("p", 1, new PathPoint(P.WaitScript, Value: 1), new PathPoint(P.Pause, Frames: 100000));
        var (world, walker, _) = PathFollowerTests.World(Array.Empty<FlagObject>(), new[] { path },
            "func void patrolscript0001(string who)\n{\nsleep 20\n}\n");
        Assert.True(world.Scripts.Execute("ai2_dopath walker p").Ok);
        var brain = (ScriptedBrain)walker.Brain;
        AiFights.RunUntil(world, () => Field<ScriptTask?>(brain.Current!, "_task") is { Alive: false }, 100);
        Assert.Equal(0, brain.Current!.Index);
        var fresh = () =>
        {
            var w = LevelWorlds.World(world.Data, world.Options, BoxCollisionWorld.Flat());
            w.DebugPrinted += _ => { };
            return w;
        };
        Assert.Null(Field<ScriptTask?>(BrainOf(Restored(world, fresh), "walker").Current!, "_task"));
        TwinRun.CheckNow(world, fresh, ticks: 20);
        Assert.Equal(1, brain.Current!.Index);
    }

    [Fact]
    public void A_stuck_walker_is_logged_by_the_restored_follower_too()
    {
        // No navigation: walking straight into a wall, the Unstuck event of a follower made by the load must reach the log.
        var collision = () => BoxCollisionWorld.Flat().Add(new Vector3(-200, 0, 80), new Vector3(200, 40, 85));
        var flags = new[] { PathFollowerTests.Flag(1, 0, 150), PathFollowerTests.Flag(2, 0, 20) };
        var path = PathFollowerTests.Path("p", 1, PathFollowerTests.Mode(PathMovementMode.Run), new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.MoveToFlag, Flag: 2), new PathPoint(P.Guard, Flag: 2, Frames: 0));
        var (world, walker, _) = PathFollowerTests.World(flags, new[] { path }, collision: collision());
        Assert.True(world.Scripts.Execute("ai2_dopath walker p").Ok);
        var brain = (ScriptedBrain)walker.Brain;
        AiFights.RunUntil(world, () => walker.Fighter.Position.Z > 70, 300);
        Assert.Empty(world.Brains.Unsticks);
        var fresh = Fresh(world, collision);
        var twin = Restored(world, fresh);
        for (int i = 0; i < 400 && world.Brains.Unsticks.Count == 0; i++)
        {
            world.Step();
            twin.Step();
        }
        Assert.Equal(new[] { "unstick walker p #1" }, world.Brains.Unsticks);
        Assert.Equal(world.Brains.Unsticks, twin.Brains.Unsticks);
        Assert.Equal(brain.Current!.Index, BrainOf(twin, "walker").Current!.Index);
    }

    [Fact]
    public void A_routed_walker_s_path_skip_reaches_the_log_after_a_load()
    {
        // The door locks while it waits: each plan fails, and the fourth skips the point: PathSkipped of a follower made by the load.
        var path = PathFollowerTests.Path("p", 5, new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.Pause, Frames: 100000));
        var world = DoorHall(path);
        var brain = BrainOf(world, "walker");
        AiFights.RunUntil(world, () => brain.Current?.Nav?.State == NavMoveState.WaitingForDoor, 600);
        Assert.True(world.Scripts.Execute("door_lock 1").Ok);
        var twin = Restored(world, FreshNav(world));
        for (int i = 0; i < 2000 && world.Brains.PathErrors.Count == 0; i++)
        {
            world.Step();
            twin.Step();
        }
        Assert.Equal(new[] { "nopath walker p #0" }, world.Brains.PathErrors);
        Assert.Equal(world.Brains.PathErrors, twin.Brains.PathErrors);
        Assert.Equal(world.StateHash(), twin.StateHash());
    }

    [Fact]
    public void A_routed_walker_s_wall_run_reaches_the_log_after_a_load()
    {
        // Through both links a load makes: the mover's WallRun to its follower's, the follower's to the brains' log.
        var (world, brain, _) = NavMoverTests.Blocked();
        AiFights.RunUntil(world, () => brain.Current?.Nav?.Route is not null, 30);
        Assert.Empty(world.Brains.WallRuns);
        var twin = Restored(world, FreshNav(world));
        var lines = new List<string>();
        twin.Log.Output = lines.Add;
        for (int i = 0; i < 600 && world.Brains.WallRuns.Count == 0; i++)
        {
            world.Step();
            twin.Step();
        }
        Assert.Equal(new[] { "wallrun walker path errand #1" }, world.Brains.WallRuns);
        Assert.Equal(world.Brains.WallRuns, twin.Brains.WallRuns);
        Assert.Contains("wallrun walker path errand #1", lines);
        Assert.Equal(world.StateHash(), twin.StateHash());
    }

    /// <summary>An L of corridors with a wall across its second arm that the grid does not know: the walker turns the corner (waypoint 1) and stalls on the wall.</summary>
    private static LevelWorld Elbow(CharacterPlacement walker, PatrolPath path)
    {
        var rows = new string[20];
        for (int z = 0; z < 20; z++) rows[z] = z < 4 ? new string('.', 30) : new string('#', 26) + "....";
        return NavWorlds.World(NavWorlds.FromMap(4, rows), new Vector3(-400, 0, -400), new[] { walker }, characters: PathFollowerTests.Paths(path),
            boxes: new[] { new Box(new Vector3(100, 0, 44), new Vector3(120, 40, 46)) }, main: $"ai2_dopath {walker.Name} {path.Name}");
    }

    [Fact]
    public void A_mover_that_failed_past_its_first_waypoint_can_be_saved_with_the_stale_index()
    {
        // NavMover.Fail clears the waypoints and leaves Waypoint: a legal state, until the next Refine or Reset. It is in the hash.
        var path = PathFollowerTests.Path("p", 1, PathFollowerTests.Mode(PathMovementMode.Run), new PathPoint(P.MoveToPoint, Point: new Vector3(110, 0, 70)), new PathPoint(P.Pause, Frames: 100000));
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = new Vector3(8, 0, 8), Scripts = CharacterScripts.None };
        var world = Elbow(walker, path);
        var brain = BrainOf(world, "walker");
        AiFights.RunUntil(world, () => brain.Current?.Nav is { State: NavMoveState.Failed, Waypoint: > 0, Waypoints.Count: 0 }, 900);
        var mover = brain.Current!.Nav!;
        Assert.Null(mover.Route);
        Assert.False(Field<bool>(mover, "_refined"));
        var theirs = BrainOf(Restored(world, FreshNav(world)), "walker").Current!.Nav!;
        Assert.Equal((mover.Waypoint, mover.State, mover.PathErrors), (theirs.Waypoint, theirs.State, theirs.PathErrors));
        TwinRun.CheckNow(world, FreshNav(world), ticks: 300);
    }

    [Fact]
    public void A_waypoint_past_the_list_of_a_refined_route_is_still_refused()
    {
        // The bound the stale case must not lose: refined, MoveEnd indexes by it unguarded. A refined route's Waypoint may reach the count, never pass it.
        var (world, fresh) = Busy();
        var mover = BrainOf(world, "walker").Current!.Nav!;
        Assert.True(Field<bool>(mover, "_refined"));
        var route = Written(world, w => StateCodecs.Route(w, mover.Route));
        Assert.Contains("a route's waypoint", RefuseIn("COMB", Written(world, mover.VisitState), world, fresh, bytes =>
            BitConverter.TryWriteBytes(bytes.AsSpan(bytes.AsSpan().IndexOf(route) + route.Length + 4), mover.Waypoints.Count + 1)));
    }

    [Fact]
    public void A_fighter_fallen_as_far_as_a_fall_can_go_can_be_saved()
    {
        // No kill plane: falling caps near -4 a tick, and a float stops moving by that near -6.7e7 (its step passes 8). Every later save in such a session must still load.
        var (world, guard, _) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 500), forced: false);
        var far = new Vector3(0, -6.8e7f, 500);
        guard.Controller.Teleport(far);
        AiFights.Run(world, 5);
        Assert.False(guard.Controller.OnFloor);
        Assert.True(guard.Position.Y < -6e7f, $"at {guard.Position}");
        TwinRun.CheckNow(world, Fresh(world), ticks: 30);
        // Past what any fall reaches is still no place.
        var c = guard.Controller;
        var at = new[] { c.Position.X, c.Position.Y, c.Position.Z, c.Facing }.SelectMany(BitConverter.GetBytes).ToArray();
        Assert.Contains("a position", Refuse(world, Fresh(world), "COMB", bytes =>
        {
            int place = bytes.AsSpan().IndexOf(at);
            Assert.True(place >= 0);
            BitConverter.TryWriteBytes(bytes.AsSpan(place + 4), -1e10f);
        }));
    }

    [Fact]
    public void A_brain_constructor_during_a_restore_leaves_no_trace()
    {
        var flags = new[] { PathFollowerTests.Flag(1, 50, 50), PathFollowerTests.Flag(2, 0, 90) };
        var path = PathFollowerTests.Path("p", 5, new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.MoveToFlag, Flag: 2), new PathPoint(P.Pause, Frames: 100000));
        var (world, walker, _) = PathFollowerTests.World(flags, new[] { path }, job: CharacterJob.Patrol, patrolId: 5);
        var brain = (ScriptedBrain)walker.Brain;
        AiFights.RunUntil(world, () => brain.Current!.Index == 1, 600);   // the constructor would have it at 0
        var (ai, melee) = ((SimRandom)brain.Ai.Random, (SimRandom)Field<Random>(brain.Melee, "_random"));
        var fresh = () =>
        {
            var w = LevelWorlds.World(world.Data, world.Options, BoxCollisionWorld.Flat());
            w.DebugPrinted += _ => { };
            return w;
        };
        var twin = fresh();
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        var theirs = BrainOf(twin, "walker");
        Assert.Equal(1, theirs.Current!.Index);
        Assert.True(theirs.OnJob);
        Assert.Equal((path.ObjectId, path.Name, path.PatrolId, path.ReturnToNearest), (theirs.Job!.ObjectId, theirs.Job.Name, theirs.Job.PatrolId, theirs.Job.ReturnToNearest));
        Assert.Equal(path.Points, theirs.Job.Points);
        Assert.Equal(path.Points, theirs.Current.Path.Points);
        Assert.Equal(ai.Inext, ((SimRandom)theirs.Ai.Random).Inext);
        Assert.Equal(ai.SeedArray, ((SimRandom)theirs.Ai.Random).SeedArray);
        Assert.Equal(melee.SeedArray, ((SimRandom)Field<Random>(theirs.Melee, "_random")).SeedArray);
        Assert.Empty(world.Brains.PathErrors.Concat(twin.Brains.PathErrors));
        Assert.Empty(DeepCompare.Diff(world, twin, world.GhostsNow()));
        TwinRun.CheckNow(world, fresh, ticks: 120);
    }

    // ---- Memory ----

    [Fact]
    public void An_ai_that_saw_her_remembers_the_contact_and_its_focus_is_the_same_object()
    {
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), forced: false);
        AiFights.RunUntil(world, () => brain.Ai.Focus is not null && brain.Ai.Focus.Character == world.Player, 300);
        Assert.Same(brain.Ai.Focus, brain.Ai.Knowledge.Find(world.Player));
        var twin = Restored(world);
        var ai = BrainOf(twin, "guard").Ai;
        Assert.Same(ai.Focus, ai.Knowledge.Contacts[0]);
        Assert.Same(twin.Player, ai.Focus!.Character);
        var mine = brain.Ai.Focus!;
        Assert.Equal((mine.LastKnown, mine.FirstPostedAt, mine.Strength), (ai.Focus.LastKnown, ai.Focus.FirstPostedAt, ai.Focus.Strength));
        Assert.Equal(brain.Ai.Alert.Level, ai.Alert.Level);
        Assert.Equal(brain.Ai.Clock, ai.Clock);
        TwinRun.CheckNow(world, Fresh(world), ticks: 600);
    }

    [Fact]
    public void A_focus_no_longer_in_the_list_is_kept_by_value()
    {
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), forced: false);
        AiFights.RunUntil(world, () => brain.Ai.Focus is not null && brain.Ai.Focus.Character == world.Player, 300);
        var focus = brain.Ai.Focus!;
        brain.Ai.Knowledge.Remove(world.Player!);
        Assert.Null(brain.Ai.Knowledge.Find(world.Player));
        var twin = Restored(world);
        var ai = BrainOf(twin, "guard").Ai;
        Assert.DoesNotContain(ai.Focus!, ai.Knowledge.Contacts);
        Assert.Equal((focus.LastKnown, focus.Strength, focus.FirstPostedAt), (ai.Focus!.LastKnown, ai.Focus.Strength, ai.Focus.FirstPostedAt));
        Assert.Empty(DeepCompare.Diff(world, twin, world.GhostsNow()));
    }

    [Fact]
    public void Unimportant_noises_and_the_scripts_an_ai_queued_are_there_after_a_load()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 300), forced: false);
        world.Player!.Controller.Teleport(new Vector3(-900, 0, -900));
        Assert.False(brain.Ai.Unimportant.Count(world.Player, 10, 6, 240));
        Assert.False(brain.Ai.Unimportant.Count(null, 12, 6, 240));
        var scripts = Field<System.Collections.IList>(world.Ai, "_scripts");
        var theirs = BrainOf(Restored(world), "guard");
        var counted = new SortedDictionary<int, (int, int)>(Field<Dictionary<int, (int, int)>>(theirs.Ai.Unimportant, "_runs"));
        Assert.Equal((10, 1), counted[world.Player.Id]);
        Assert.Equal((12, 1), counted[-1]);
        Assert.Empty(scripts);
        TwinRun.CheckNow(world, Fresh(world), ticks: 60);
    }

    [Fact]
    public void A_combat_script_due_is_run_once_by_the_restored_world()
    {
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), forced: false, script: "func void fought(string who)\n{\ndprint(who)\n}",
            scripts: CharacterScripts.None with { Combat = "fought" });
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        var queued = Field<System.Collections.IList>(world.Ai, "_scripts");
        // Queued between phases of one tick; here put straight in, as Perception would have, so a save sees it waiting.
        queued.Add((world.Characters.Find(BslValue.Of("guard"))!, "fought", "test"));
        var twinLog = new List<string>();
        var fresh = () =>
        {
            var w = LevelWorlds.World(world.Data, world.Options, BoxCollisionWorld.Flat());
            w.DebugPrinted += twinLog.Add;
            return w;
        };
        var twin = Restored(world, fresh);
        Assert.Single(Field<System.Collections.IList>(twin.Ai, "_scripts"));
        world.Step();
        twin.Step();
        Assert.Equal(new[] { "guard" }, log);
        Assert.Equal(log, twinLog);
        Assert.Equal(brain.Ai.State, BrainOf(twin, "guard").Ai.State);
    }

    [Fact]
    public void An_alarm_run_keeps_its_console_and_its_fight_back()
    {
        var hall = NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 100), 4).ToArray());
        var console = ConsoleTests.Facing(7000, 4, 380, 12, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true);
        var (world, runner) = AlarmTests.Runner(hall, new Vector3(8, 0, 6), new[] { console }, team: CharacterTeam.Syndicate);
        Assert.True(world.Scripts.Execute("ai2_doalarm runner 4").Ok);
        world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        var fresh = FreshNav(world);
        // The run itself.
        AiFights.Run(world, 30);
        var twin = Restored(world, fresh);
        var running = BrainOf(twin, "runner");
        Assert.Same(twin.Consoles.WithId(4).Single(), running.Alarm);
        Assert.True(running.Ai.AlarmRunning);
        Assert.Equal(runner.AlarmRuns, running.AlarmRuns);
        Assert.Equal(Field<int>(runner, "_alarmUntil"), Field<int>(running, "_alarmUntil"));
        TwinRun.CheckNow(world, fresh, ticks: 120);
        // Its fight back.
        var her = world.Player!;
        her.Controller.Teleport(runner.Character.Fighter.Position + new Vector3(30, 0, 0));
        for (int i = 0; i < 3; i++) runner.Ai.TookDamage(her, 10);
        world.Step();
        Assert.Equal(AiState.Combat, runner.State);
        Assert.NotNull(runner.Alarm);
        Assert.True(runner.Ai.AlarmFightUntil >= 0);
        twin = Restored(world, fresh);
        var fighting = BrainOf(twin, "runner");
        Assert.Equal(runner.Ai.AlarmFightUntil, fighting.Ai.AlarmFightUntil);
        Assert.Equal(runner.Ai.AlarmDamage, fighting.Ai.AlarmDamage);
        Assert.Same(twin.Player, fighting.Ai.CombatTarget);
        TwinRun.CheckNow(world, fresh, ticks: 500);   // fight, back to the run, the console's use
        Assert.Equal(AiState.Alarm, runner.State);
    }

    [Fact]
    public void An_alarm_run_with_path_errors_waits_out_its_retry_clock()
    {
        var nav = NavWorlds.FromMap(4, "............D............", "............D............", "............D............", "............D............");
        var console = ConsoleTests.Facing(7000, 6, 88, 10, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true);
        var (world, runner) = AlarmTests.Runner(nav, new Vector3(8, 0, 6), new[] { console }, new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 5) });
        world.Scripts.Execute("ai2_doalarm runner 6");
        world.Step();
        world.Scripts.Execute("door_lock 1");
        AiFights.RunUntil(world, () => runner.AlarmErrors == 1 && Field<int>(runner, "_alarmRetryAt") > world.Tick, 120);
        var theirs = BrainOf(Restored(world, FreshNav(world)), "runner");
        Assert.Equal(1, theirs.AlarmErrors);
        Assert.Equal(Field<int>(runner, "_alarmRetryAt"), Field<int>(theirs, "_alarmRetryAt"));
        TwinRun.CheckNow(world, FreshNav(world), ticks: ScriptedBrain.RouteRetryTicks * 2);
    }

    [Fact]
    public void A_character_a_brain_fights_may_leave_the_world_and_stays_a_ghost()
    {
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(30, 0, 40), forced: false);
        Assert.True(world.Scripts.Execute("ai2_attack guard pal").Ok);
        Assert.True(world.Scripts.Execute("ai2_passive pal 0").Ok);
        var pal = world.Characters.Find(BslValue.Of("pal"))!.Fighter;
        AiFights.RunUntil(world, () => brain.Melee.Target == pal && Field<Fighter?>(brain, "_switchTarget") == pal, 200);
        Assert.True(world.Scripts.Execute("chr_delete pal").Ok);
        Assert.DoesNotContain(pal, world.Combat.Fighters);
        Assert.Same(pal, Field<Fighter?>(brain, "_switchTarget"));   // the next think moves it on
        Assert.Contains(pal, world.GhostsNow());
        var fresh = Fresh(world);
        TwinRun.CheckNow(world, fresh, ticks: 300);
    }

    // ---- A corrupt file ----

    /// <summary>Melee, gun, follower, door, console: a world with something alive in each section this task saves.</summary>
    private static (LevelWorld World, Func<LevelWorld> Fresh) Busy()
    {
        var path = PathFollowerTests.Path("p", 5, new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.Pause, Frames: 100000));
        var thug = SpawnTests.Placement(3, "thug") with { Position = new Vector3(40, 0, 6), MeleeId = 39, CombatId = 0, Scripts = CharacterScripts.None };
        var world = NavWorlds.World(NavWorlds.FromMap(4,
                "............D............",
                "............D............",
                "............D............",
                "............D............"), new Vector3(12, 0, 8),
            new[]
            {
                SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = new Vector3(4, 0, 6), Scripts = CharacterScripts.None, Job = CharacterJob.Patrol, PatrolId = 5 },
                thug,
                SpawnTests.Placement(4, "gun", team: CharacterTeam.Syndicate) with { Position = new Vector3(20, 0, 14), MeleeId = -1, CombatId = 0, Scripts = CharacterScripts.None },
            }, new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 12) },
            flags: new[] { Beyond }, characters: PathFollowerTests.Paths(path), doorHalfWidth: 8, main: "chr_invincible 0 1\nai2_attack thug 0\nai2_attack gun 0");
        AiFights.Run(world, 120);
        return (world, FreshNav(world));
    }

    [Fact]
    public async Task A_brain_section_with_a_changed_byte_loads_or_ends_in_a_snapshot_exception_and_what_loads_steps_on()
    {
        var scenes = new List<(LevelWorld World, Func<LevelWorld> Fresh)> { Busy() };
        var (gun, _, gunBrain) = AiFights.Gunman(CombatChoiceTests.StandAndFire, new Vector3(0, 0, 100));
        AiFights.RunUntil(gun, () => gunBrain.ShotsFired > 0, 300);
        scenes.Add((gun, Fresh(gun)));
        var melee = LevelWorlds.World(MeleeSamples.Gang(3));
        melee.Start();
        AiFights.RunUntil(melee, () => melee.Combat.MeleeTokens.Holders(melee.Player!).Count == 2);
        scenes.Add((melee, Fresh(melee)));
        var random = new Random(Mutation.Seed);
        int refused = 0, loaded = 0;
        foreach (var (world, fresh) in scenes)
        {
            var s = world.Capture("test");
            var mine = new ILevelSystem[] { world.Nav, world.Ai, world.Brains }.Select(system => SectionName(world, system)).Append("COMB").ToHashSet();
            foreach (var section in s.Sections.Where(x => mine.Contains(x.Tag)))
                for (int i = 0; i < Mutation.PerSection; i++)
                {
                    var bytes = section.Bytes.ToArray();
                    if (bytes.Length == 0) break;
                    int at = random.Next(bytes.Length);
                    bytes[at] = random.Next(4) switch { 0 => 0xFF, 1 => 0x7F, 2 => 0, _ => (byte)random.Next(256) };
                    var sections = s.Sections.Select(x => x.Tag == section.Tag ? (x.Tag, bytes) : (x.Tag, x.Bytes)).ToList();
                    var bad = new Snapshot { GameVersion = "test", Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = sections };
                    // A corrupt file must end, too: a value that hangs a loop is as bad as one that throws something else.
                    var run = Task.Run(() =>
                    {
                        var twin = fresh();
                        try
                        {
                            twin.Restore(Snapshot.Parse(bad.ToBytes()));
                        }
                        catch (SnapshotException)
                        {
                            return false;
                        }
                        for (int t = 0; t < 4; t++) twin.Step();   // whatever loads must not blow up when stepped
                        return true;
                    });
                    bool finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(30))) == run;
                    Assert.True(finished, $"{section.Tag} byte {at} = {bytes[at]} hangs");
                    if (await run) loaded++;
                    else refused++;
                }
        }
        Assert.True(refused > 0 && loaded > 0, $"{refused} refused, {loaded} loaded");
    }

    /// <summary>The fuzz's size: the suite's; ONI_FUZZ_MUTATIONS and ONI_FUZZ_SEED widen it for one run by hand.</summary>
    private static class Mutation
    {
        public static readonly int PerSection = int.TryParse(Environment.GetEnvironmentVariable("ONI_FUZZ_MUTATIONS"), out int n) ? n : 60;
        public static readonly int Seed = int.TryParse(Environment.GetEnvironmentVariable("ONI_FUZZ_SEED"), out int n) ? n : 8;
    }

    private static string SectionName(LevelWorld world, ILevelSystem system) => $"S{world.Systems.ToList().IndexOf(system):000}";

    /// <summary>A section with one int at a known place changed, restored.</summary>
    private static string Refuse(LevelWorld world, Func<LevelWorld> fresh, string section, Action<byte[]> corrupt)
    {
        var s = world.Capture("test");
        var sections = s.Sections.Select(x =>
        {
            if (x.Tag != section) return (x.Tag, x.Bytes);
            var bytes = x.Bytes.ToArray();
            corrupt(bytes);
            return (x.Tag, bytes);
        }).ToList();
        var bad = new Snapshot { GameVersion = "test", Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = sections };
        return Assert.Throws<SnapshotException>(() => fresh().Restore(Snapshot.Parse(bad.ToBytes()))).Message;
    }

    /// <summary>The bytes one owner wrote, to find it in its section.</summary>
    private static byte[] Written(LevelWorld world, Action<IStateVisitor> body)
    {
        var writer = new StateWriter(new StateTables(world));
        body(writer);
        return writer.ToArray();
    }

    [Fact]
    public void A_route_hint_or_stamp_a_file_could_index_by_is_refused()
    {
        var (world, fresh) = Busy();
        var walker = BrainOf(world, "walker");
        var mover = walker.Current!.Nav!;
        Assert.NotNull(mover.Route);
        Assert.NotEmpty(world.Nav.Stamped);
        string nav = SectionName(world, world.Nav);
        // The first stamp's room: after the fixed arrays, the changed rooms, the queue and the hints comes the stamps' count, then each stamp begins with its room.
        int named = Written(world, w => w.Str(world.Nav.GetType().Name)).Length;   // a system's section starts with its name (final review I2)
        Assert.Contains("a stamp's room", Refuse(world, fresh, nav, bytes =>
        {
            int count = BitConverter.ToInt32(bytes, named);
            int at = named + 4 + count;                                          // the lets (bools are one byte each)
            at += 4 + 4 * BitConverter.ToInt32(bytes, at);                       // the rooms' versions
            at += 4 + 4 * BitConverter.ToInt32(bytes, at);                       // the changed rooms
            Assert.Equal(0, BitConverter.ToInt32(bytes, at));                    // the queue, empty
            at += 4;
            at += 4 + 8 * BitConverter.ToInt32(bytes, at);                       // the hints: a fighter and a room
            Assert.True(BitConverter.ToInt32(bytes, at) > 0);
            BitConverter.TryWriteBytes(bytes.AsSpan(at + 4), 9999);
        }));
        // A leg of the route that is not in it: Leg is the int after the route's bytes, in the mover's, in the fighter's.
        var route = Written(world, w => StateCodecs.Route(w, mover.Route));
        Assert.Contains("a route's leg", RefuseIn("COMB", Written(world, mover.VisitState), world, fresh, bytes =>
        {
            int at = bytes.AsSpan().IndexOf(route);
            BitConverter.TryWriteBytes(bytes.AsSpan(at + route.Length), 9999);
        }));
    }

    [Fact]
    public void A_token_entry_in_no_fight_and_a_fight_member_without_its_entry_are_refused()
    {
        var world = LevelWorlds.World(MeleeSamples.Gang(2));
        world.Start();
        var her = world.Player!;
        AiFights.RunUntil(world, () => world.Combat.MeleeTokens.Attackers(her) == 2);
        var fresh = Fresh(world);
        // Entries are the owner's last items: fighter, target id, holds, expires (4 + 4 + 1 + 4 bytes); the last entry's target id names no fight.
        var tokens = Written(world, world.Combat.MeleeTokens.VisitState);
        Assert.Contains("in no fight", RefuseIn("COMB", tokens, world, fresh, bytes => BitConverter.TryWriteBytes(bytes.AsSpan(bytes.Length - 9), 7777)));
        // The first entry (entries go by fighter id) names the other guard too: one attacker of the fight has no entry left.
        var ids = world.Combat.MeleeTokens.Members(her).Select(f => f.Id).Order().ToArray();
        Assert.Contains("without its entry", RefuseIn("COMB", tokens, world, fresh, bytes =>
        {
            int entry = bytes.Length - 13 * 2;
            Assert.Equal(ids[0], BitConverter.ToInt32(bytes, entry));
            BitConverter.TryWriteBytes(bytes.AsSpan(entry), ids[1]);
        }));
    }

    [Fact]
    public void A_technique_a_focus_or_a_mode_a_file_names_that_does_not_exist_is_refused()
    {
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 20));
        AiFights.RunUntil(world, () => brain.Melee.Current is not null && brain.Ai.Focus is not null, 300);
        var fresh = Fresh(world);
        // The technique: the list and the index come after the melee memory.
        var melee = Written(world, brain.Melee.VisitState);
        var memory = Written(world, brain.Melee.Memory.VisitState);
        Assert.Contains("no technique", RefuseIn("COMB", melee, world, fresh, bytes =>
        {
            int at = bytes.AsSpan().IndexOf(memory);
            BitConverter.TryWriteBytes(bytes.AsSpan(at + memory.Length + 4), 9999);
        }));
        Assert.Contains("no technique", RefuseIn("COMB", melee, world, fresh, bytes =>
        {
            int at = bytes.AsSpan().IndexOf(memory);
            BitConverter.TryWriteBytes(bytes.AsSpan(at + memory.Length), 77);
        }));
        // The firing mode of the sparring body's gun and the shape of a saved queue are covered by the fuzz; a generator by SystemStateTests.
    }

    [Theory]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NaN)]
    [InlineData(1e30f)]
    public void A_facing_a_wrap_loop_would_never_leave_is_refused(float facing)
    {
        // CharacterController.Wrap subtracts 2π until it is in range: at 1e30 that changes nothing, and it never ends.
        var (world, guard, _) = AiFights.Brawler(AiFights.Brawl, new Vector3(3, 0, 20));
        AiFights.Run(world, 2);
        var c = guard.Controller;
        var at = new[] { c.Position.X, c.Position.Y, c.Position.Z, c.Facing }.SelectMany(BitConverter.GetBytes).ToArray();
        Assert.Contains("a facing", Refuse(world, Fresh(world), "COMB", bytes =>
        {
            int place = bytes.AsSpan().IndexOf(at);
            Assert.True(place >= 0);
            BitConverter.TryWriteBytes(bytes.AsSpan(place + 12), facing);
        }));
    }

    [Fact]
    public void The_path_and_route_codecs_read_every_field()
    {
        Assert.Empty(FieldGuard.ProblemsOf(typeof(PatrolPath), (typeof(StateCodecs), nameof(StateCodecs.Path))));
        Assert.Empty(FieldGuard.ProblemsOf(typeof(PathPoint), (typeof(StateCodecs), nameof(StateCodecs.Point))));
        Assert.Empty(FieldGuard.ProblemsOf(typeof(NavRoute), (typeof(StateCodecs), nameof(StateCodecs.Route))));
        Assert.Empty(FieldGuard.ProblemsOf(typeof(NavLeg), (typeof(StateCodecs), nameof(StateCodecs.Leg))));
    }

    private static string RefuseIn(string section, byte[] owner, LevelWorld world, Func<LevelWorld> fresh, Action<byte[]> corrupt) =>
        Refuse(world, fresh, section, bytes =>
        {
            int at = bytes.AsSpan().IndexOf(owner);
            Assert.True(at >= 0, "the owner's bytes are not in the section");
            var part = bytes.AsSpan(at, owner.Length).ToArray();
            corrupt(part);
            part.CopyTo(bytes.AsSpan(at));
        });
}
