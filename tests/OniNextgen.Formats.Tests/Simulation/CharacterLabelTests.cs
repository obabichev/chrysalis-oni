using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The debug labels above the characters (spec §3.3 Debug; the ruling "Labels").</summary>
public class CharacterLabelTests
{
    private static readonly FlagObject[] Flags = { Flag(1, 0, 50), Flag(2, 0, 400) };

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void A_path_walker_shows_its_name_team_and_path_point()
    {
        var walk = Path("walk", 5, new PathPoint(P.MoveToFlag, Flag: 2));
        var (world, walker, _) = World(Flags, new[] { walk }, job: CharacterJob.Patrol, patrolId: 5);
        world.Step();
        Assert.Equal("walker · TCTF\npath walk #0\nai: low · job · -", CharacterLabel.Text(world, walker.Fighter));
        Assert.Equal("konoko · Konoko\nplayer", CharacterLabel.Text(world, world.Player!));
    }

    [Fact]
    public void A_film_actor_shows_the_film_and_its_frame()
    {
        var (world, walker, _) = World(Flags, Array.Empty<PatrolPath>());
        var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn walker\nplayback walker walk\n}" },
            placements: world.Data.Placements, objects: LevelWorlds.Objects(flags: Flags,
                films: new[] { FilmPlayerTests.Film("walk", new Vector3(0, 0, 50), 0, 120) }), characters: world.Data.Characters);
        world = LevelWorlds.World(data);
        world.Start();
        walker = world.Characters.Find(BslValue.Of("walker"))!;
        Run(world, 10);
        Assert.Equal("walker · TCTF\nfilm walk 10/120\nai: low · job · -", CharacterLabel.Text(world, walker.Fighter));
    }

    [Fact]
    public void A_fighting_ai_names_its_opponent_and_a_dead_one_says_so()
    {
        var (world, walker, _) = World(Flags, Array.Empty<PatrolPath>(), team: CharacterTeam.Syndicate);
        var brain = Assert.IsType<ScriptedBrain>(walker.Brain);
        for (int i = 0; i < 600 && !brain.Fighting; i++) world.Step();
        Assert.True(brain.Fighting);
        Assert.Equal("walker · Syndicate\nclose in konoko\nai: combat · combat · definite", CharacterLabel.Text(world, walker.Fighter));

        world.Scripts.Execute("chr_set_health walker 0");
        Run(world, 2);
        Assert.Equal("walker · Syndicate · dead\ndead", CharacterLabel.Text(world, walker.Fighter));
    }

    [Fact]
    public void Ai_line_shows_alert_state_and_top_contact()
    {
        // 5b-1: a scripted AI's alert, state and top contact strength; the debug overlay adds its clock.
        var (world, walker, _) = World(Flags, Array.Empty<PatrolPath>(), team: CharacterTeam.Syndicate);
        var brain = Assert.IsType<ScriptedBrain>(walker.Brain);
        world.Scripts.Execute("ai2_makeignoreplayer walker 1");
        world.Step();
        Assert.Equal("walker · Syndicate\nidle\nai: low · job · -", CharacterLabel.Text(world, walker.Fighter));
        brain.Ai.Hear(AiBrainTests.Heard(AiSoundType.Gunshot, world.Player!), true);
        world.Step();
        Assert.Equal("walker · Syndicate\npursuit GoTo\nai: high · pursuit · strong", CharacterLabel.Text(world, walker.Fighter));
        Assert.Equal("high · pursuit · strong", CharacterLabel.Ai(brain.Ai));
        Assert.Equal("konoko · Konoko\nplayer", CharacterLabel.Text(world, world.Player!));   // the player has none
    }

    [Fact]
    public void The_melee_line_names_technique_move_token_and_reaction()
    {
        // 5b-3 Task 9: a guard fighting Konoko hand to hand shows its technique and move, whether it holds an attack token
        // and its last reaction to her attacks; the F11 overlay shows the same line. None while it closes in or stands
        // passive.
        var world = LevelWorlds.World(MeleeSamples.Gang(1));
        world.Start();
        var guard = world.Characters.Find(BslValue.Of("g0"))!;
        var brain = (ScriptedBrain)guard.Brain;
        Assert.Null(CharacterLabel.Melee(brain));
        for (int i = 0; i < 300 && brain.Melee.MoveIndex < 2; i++) world.Step();
        Assert.Equal($"{brain.Melee.Current!.Name} #2 · token · none", CharacterLabel.Melee(brain));
        Assert.Equal($"g0 · Syndicate\n{brain.Activity}\nai: combat · combat · definite\nmelee: {brain.Melee.Current.Name} #2 · token · none",
            CharacterLabel.Text(world, guard.Fighter));
        Assert.StartsWith("fight konoko · ", brain.Activity);

        // Konoko jabs it from in front: it notices (Notice 100) and, with no evade to dodge with, blocks.
        for (int i = 0; i < 600 && brain.Melee.LastReaction == MeleeReaction.None; i++)
        {
            var her = world.Player!;
            if (i % 40 == 0)
            {
                her.Controller.Teleport(guard.Fighter.Position + new Vector3(guard.Fighter.Forward.X, 0, guard.Fighter.Forward.Y) * 8);
                her.Controller.SetFacing(guard.Fighter.Facing + MathF.PI);
                her.Controller.TryStart(AnimationType.Punch, force: true);
            }
            world.Step();
        }
        Assert.Equal(MeleeReaction.Blocked, brain.Melee.LastReaction);
        Assert.EndsWith(" · blocked", CharacterLabel.Melee(brain));

        world.Scripts.Execute("ai2_passive g0 1");
        world.Step();
        Assert.Null(CharacterLabel.Melee(brain));
        Assert.DoesNotContain("melee: ", CharacterLabel.Text(world, guard.Fighter));
    }

    [Fact]
    public void A_task_stalled_on_the_character_is_listed_with_its_function_and_labels_never_change_the_world()
    {
        var (world, walker, _) = World(Flags, Array.Empty<PatrolPath>(), "func void watch(void)\n{\nchr_wait_health walker 10\n}");
        world.Scripts.Execute("watch");
        world.Step();
        Assert.Equal("walker · TCTF\nidle\nai: low · job · -\nwaits: watch (chr_wait_health walker)", CharacterLabel.Text(world, walker.Fighter));
        Assert.Equal("konoko · Konoko\nplayer", CharacterLabel.Text(world, world.Player!));

        // Reading a label creates nothing in the world (no override record): the state hash is unchanged.
        var (other, otherWalker, _) = World(Flags, Array.Empty<PatrolPath>(), "func void watch(void)\n{\nchr_wait_health walker 10\n}");
        other.Scripts.Execute("watch");
        other.Step();
        Assert.Equal(other.StateHash(), world.StateHash());
        Run(world, 30);
        Run(other, 30);
        _ = CharacterLabel.Text(other, otherWalker.Fighter);
        Assert.Equal(other.StateHash(), world.StateHash());
    }

    /// <summary>
    /// Two rooms, 4-unit cells: room 0 (x 0..44) and room 1 (x 52..96), z 0..16, a door frame at x 48 (midpoint
    /// (48, 0, 6)) with door 1 in it (activation radius 12, so the walker waits for it to open); the walker at
    /// <paramref name="x"/> (default 8: in room 0), flag 1 at (88, 0, 6) in room 1.
    /// </summary>
    private static LevelWorld DoorWorld(DoorFlags flags = 0, float x = 8) => NavWorlds.World(NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............"), new Vector3(-400, 0, -400),
        new[] { SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Position = new Vector3(x, 0, 6), Scripts = CharacterScripts.None } },
        new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), flags, yaw: 90, radius: 12) },
        flags: new[] { Flag(1, 88, 6) }, doorHalfWidth: 8);

    private static string Nav(LevelWorld world, string name) =>
        CharacterLabel.Text(world, world.Characters.Find(BslValue.Of(name))!.Fighter).Split('\n').Single(l => l.StartsWith("nav: "));

    [Fact]
    public void Route_line_shows_leg_door_wait_yield_and_errors()
    {
        // Ruling "Debug views": a scripted AI's route following, as the label's nav line and the F11 overlay show it.
        var world = DoorWorld();
        var walker = world.Characters.Find(BslValue.Of("walker"))!;
        Assert.Null(CharacterLabel.Route(world, null));
        Assert.Null(CharacterLabel.MoverOf(world, walker.Fighter));   // no routed step yet: no nav line
        Assert.DoesNotContain("nav: ", CharacterLabel.Text(world, walker.Fighter));
        Assert.True(world.Scripts.Execute("ai2_movetoflag walker 1").Ok);
        Run(world, 2);
        Assert.Equal("nav: route 1/2", Nav(world, "walker"));
        for (int i = 0; i < 600 && CharacterLabel.MoverOf(world, walker.Fighter)?.State != NavMoveState.WaitingForDoor; i++) world.Step();
        Assert.Equal("nav: wait door 1", Nav(world, "walker"));
        for (int i = 0; i < 600 && CharacterLabel.MoverOf(world, walker.Fighter)?.Leg != 1; i++) world.Step();
        Assert.Equal("nav: route 2/2", Nav(world, "walker"));

        // The door locked: no route (a path error; it stands before the next try).
        var locked = DoorWorld(DoorFlags.InitialLocked);
        Assert.True(locked.Scripts.Execute("ai2_movetoflag walker 1").Ok);
        Run(locked, 2);
        Assert.Equal("nav: nopath NoRoute", Nav(locked, "walker"));

        // Outside every room it walks straight; passive, its path waits and the line goes.
        var outside = DoorWorld(x: -40);
        Assert.True(outside.Scripts.Execute("ai2_movetoflag walker 1").Ok);
        Run(outside, 2);
        Assert.Equal("nav: straight", Nav(outside, "walker"));
        outside.Scripts.Execute("ai2_passive walker 1");
        Run(outside, 2);
        Assert.DoesNotContain("nav: ", CharacterLabel.Text(outside, outside.Characters.Find(BslValue.Of("walker"))!.Fighter));

        // Two meeting head-on in a doorway too narrow to pass in: the higher id yields to the other by name.
        var rows = Enumerable.Range(0, 12).Select(r => r is >= 4 and <= 6 ? "............|............" : "...........,=,...........").ToArray();
        CharacterPlacement Walker(uint id, string name, float x) =>
            SpawnTests.Placement(id, name, team: CharacterTeam.TCTF) with { Position = new Vector3(x, 0, 20), Scripts = CharacterScripts.None };
        var crowd = NavWorlds.World(NavWorlds.FromMap(4, rows), new Vector3(-400, 0, -400), new[] { Walker(2, "a", 8), Walker(3, "b", 88) },
            flags: new[] { Flag(1, 88, 20), Flag(2, 8, 20) });
        Assert.True(crowd.Scripts.Execute("ai2_movetoflag a 1").Ok);
        Assert.True(crowd.Scripts.Execute("ai2_movetoflag b 2").Ok);
        var b = crowd.Characters.Find(BslValue.Of("b"))!.Fighter;
        for (int i = 0; i < 600 && CharacterLabel.MoverOf(crowd, b)?.State != NavMoveState.Yielding; i++) crowd.Step();
        Assert.Equal("nav: yield a", Nav(crowd, "b"));
    }

    [Fact]
    public void A_shooting_ai_s_label_has_a_gun_line()
    {
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), infinite: false);
        AiFights.RunUntil(world, () => brain.Gun.Pulls > 0, 300);
        var line = CharacterLabel.Gun(brain)!;
        Assert.Matches(@"^pistol \d+/10 · Shoot · (aim|fire) · pulls \d+ · dodges 0$", line);
        Assert.Contains($"gun: {line}", CharacterLabel.Text(world, guard));
        guard.SetHealth(0);
        Assert.Null(CharacterLabel.Gun(brain));
    }

    [Fact]
    public void A_runner_for_a_gun_has_a_gun_line_and_an_unarmed_fighter_none()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: CombatProfile.BuiltIn with { MeleeOverride = MeleeOverride.None },
            setup: CombatDriver.KonokoArmed with { Ai = OnccAi.Default with { GoForGunChance = 100 } }, particles: WeaponClasses.Library());
        world.Scripts.Execute("ai2_passive guard 1");
        var gun = world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), 10), new Vector3(40, 2, 100));
        for (int i = 0; i < 120 && !gun.Landed; i++) world.Step();
        world.Scripts.Execute("ai2_passive guard 0");
        Run(world, 3);
        Assert.Matches(@"^none · NoGun · get gun pistol#\d+ · pulls 0 · dodges 0$", CharacterLabel.Gun(brain)!);
        world.Combat.RemoveItem(gun);
        Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.Null(CharacterLabel.Gun(brain));
    }

    [Fact]
    public void Blocked_shows_only_while_the_line_is_blocked()
    {
        // Review M10.
        var (w, guard, b) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), forced: true);
        b.Gun.LineOfFire = (_, _, _, _) => false;
        Run(w, 60);
        Assert.EndsWith(" · blocked", CharacterLabel.Gun(b));
        b.Gun.LineOfFire = (_, _, _, _) => true;
        b.Gun.EndGroup();
        for (int i = 0; i < 300 && !guard.Intent.Fire; i++) w.Step();
        for (int i = 0; i < 60; i++)
        {
            w.Step();
            Assert.DoesNotContain("blocked", CharacterLabel.Gun(b));
        }
    }
}
