using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using B = OniNextgen.Formats.Templates.FilmButtons;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Films: recorded input through the normal controller (R-FILM-INPUT, R-FILM-PLAY; cutscenes.md §1.1, §1.2, §8).</summary>
public class FilmPlayerTests
{
    /// <summary>A film starting at <paramref name="at"/> facing <paramref name="facing"/> (desired the same), <paramref name="frames"/> long.</summary>
    internal static FilmRecord Film(string name, Vector3 at, float facing, int frames, params FilmKey[] keys) =>
        new(name, at, facing, facing, 0, 0, frames, null, null, keys.Length > 0 ? keys : new[] { new FilmKey(0, 0, B.None, 0) });

    /// <summary>From the origin facing +Z: Forward held for <paramref name="frames"/> ticks.</summary>
    internal static FilmRecord Walk(string name = "walk", int frames = 120) => Film(name, Vector3.Zero, 0, frames, new FilmKey(0, 0, B.Forward, 0));

    /// <summary>The player at the origin, <c>thug</c> (TCTF) ready to spawn at (0, 0, 50), the films; <c>dprint</c> lines with their tick. Started.</summary>
    private static (LevelWorld World, List<string> Log) World(string main, params FilmRecord[] films)
    {
        var thug = SpawnTests.Placement(2, "thug", team: CharacterTeam.TCTF);
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" },
            placements: new[] { LevelWorlds.Player(), thug }, objects: LevelWorlds.Objects(films: films)));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void An_interp_film_from_beyond_80_units_is_refused_and_a_near_one_glides_there_ignoring_collision()
    {
        var (world, _) = World("playback 0 far interp 20", Film("far", new Vector3(0, 0, 100), 1, 60));
        var konoko = world.Player!;
        Assert.False(world.Overrides.FilmPlaying(konoko));
        Assert.Null(konoko.Driver);
        Assert.Equal(1, konoko.Facing, 5);   // the facing snaps even when refused [L]
        Run(world, 5);
        Assert.Equal(Vector3.Zero, konoko.Position);

        (world, _) = World("playback 0 near interp 10", Film("near", new Vector3(30, 0, 40), 0, 60));
        konoko = world.Player!;
        Assert.True(world.Overrides.FilmPlaying(konoko));
        Run(world, 5);
        Assert.Equal(15, konoko.Position.X, 3);
        Assert.Equal(20, konoko.Position.Z, 3);
        Run(world, 10);
        Assert.Equal(30, konoko.Position.X, 3);
        Assert.Equal(40, konoko.Position.Z, 3);
    }

    [Fact]
    public void A_set_film_teleports_and_faces_then_idles_for_its_length()
    {
        // FILMKonokoSet's facings and aim (cutscenes.md §8), moved onto the test floor.
        var set = new FilmRecord("KonokoSet", new Vector3(20, 0, -30), 3.20018649f, 3.16893649f, 0, 0.1953125f, 26, null, null,
            new[] { new FilmKey(0, 0, B.None, 0) });
        var (world, _) = World("playback 0 KonokoSet", set);
        var konoko = world.Player!;
        Assert.Equal(new Vector3(20, 0, -30), konoko.Position);
        Assert.Equal(3.20018649f - 2 * MathF.PI, konoko.Facing, 5);
        var film = world.Overrides.For(konoko).Film!;
        Assert.Equal(3.16893649f, film.Yaw, 5);
        Assert.Equal(0.1953125f, film.AimUpDown, 6);
        Run(world, 25);
        Assert.True(world.Overrides.FilmPlaying(konoko));
        world.Step();
        Assert.False(world.Overrides.FilmPlaying(konoko));
        Assert.Null(world.Overrides.For(konoko).Film);
        Assert.Null(konoko.Driver);
        Assert.Equal(20, konoko.Position.X, 3);
        Assert.Equal(-30, konoko.Position.Z, 3);
    }

    [Fact]
    public void A_set_film_lands_an_airborne_character_standing()
    {
        // Level 1's SwingKonokoSet starts when her swing animation leaves her in the air: the teleport lands her and she
        // stands (cutscenes.md §1.2 step 4 [L]), not a fall loop playing on the floor for good.
        var set = Film("set", new Vector3(20, 0, -30), 0, 40);
        var (world, _) = World("sleep 30\nplayback 0 set", set);
        var konoko = world.Player!;
        konoko.Controller.Teleport(new Vector3(0, 200, 0));
        Run(world, 20);
        Assert.False(konoko.Controller.OnFloor);
        Assert.NotEqual(AnimationType.Stand, konoko.Controller.Animation.Type);
        Run(world, 15);
        Assert.True(world.Overrides.FilmPlaying(konoko));
        Assert.True(konoko.Controller.OnFloor);
        Assert.Equal(AnimationType.Stand, konoko.Controller.Animation.Type);
        Run(world, 40);
        Assert.Equal(AnimationType.Stand, konoko.Controller.Animation.Type);
    }

    /// <summary>
    /// R-CutsceneStand (AE level 9's first elevator: after <c>begin_cutscene</c> left her in a lying loop, the set films
    /// <c>Elev1KonokoSet01</c>/<c>Elev1KonokoSet</c> kept her lying on the lift): a plain (snap) film puts her in its own
    /// standing pose at its start, whether she lies there, is falling down from a knockdown or lies in the combat loop.
    /// </summary>
    [Theory]
    [InlineData("KONCOMfallen_back", 0)]
    [InlineData("KONCOMfallen_front", 0)]
    [InlineData("KONOKOknockdown1", 5)]
    [InlineData("KONOKOknockdown1", 40)]
    public void A_set_film_stands_a_fallen_character_up_in_its_pose(string lying, int ticks)
    {
        var set = Film("set", new Vector3(20, 0, -30), 0, 40);
        var (world, _) = World($"sleep {ticks + 2}\nplayback 0 set", set);
        var c = world.Player!.Controller;
        Run(world, 1);
        c.Play(c.Moves.Animations.First(a => a.ShortName == lying), 0);
        for (int i = 0; i < ticks + 5 && !world.Overrides.FilmPlaying(world.Player!); i++) world.Step();   // playback
        Assert.True(world.Overrides.FilmPlaying(world.Player!));
        Assert.Equal(AnimationState.Standing, c.Animation.ToState);
        Run(world, 30);
        Assert.Equal(AnimationState.Standing, c.State);
        Assert.Equal(Stance.Standing, Reactions.StanceOf(c));
        Assert.Equal(20, c.Position.X, 3);
        Assert.Equal(-30, c.Position.Z, 3);
    }

    [Fact]
    public void A_mouse_delta_turns_on_its_own_tick_only_and_look_mode_turns_the_aim()
    {
        var (world, _) = World("");
        var film = new FilmPlayer(Film("turn", Vector3.Zero, 0, 20, new FilmKey(0, 0, B.None, 0), new FilmKey(3.2f, -6.4f, B.None, 5),
            new FilmKey(0, -6.4f, B.LookMode, 8), new FilmKey(0, 0, B.None, 9)), FilmMode.FromHere, 0);
        var konoko = world.Player!;
        Assert.True(film.Start(konoko));
        var yaws = Enumerable.Range(0, 10).Select(_ => film.Next(konoko).CameraYaw - MathF.PI).ToList();
        Assert.All(yaws.Take(5), y => Assert.Equal(0, y, 6));
        Assert.All(yaws.Skip(5), y => Assert.Equal(0.1f, y, 5));   // −(−6.4)/64 on frame 5, then no more turning
        Assert.Equal(0.05f, film.AimUpDown, 5);
        Assert.Equal(0.1f, film.AimLeftRight, 5);                  // frame 8 turned the aim, not the body
        Assert.Equal(10, film.Frame);
    }

    [Fact]
    public void Held_buttons_stay_held_until_the_next_record_and_map_to_the_controls()
    {
        var (world, _) = World("");
        var film = new FilmPlayer(Film("keys", Vector3.Zero, 0.5f, 20, new FilmKey(0, 0, B.Forward | B.Walk | B.Punch, 0),
            new FilmKey(0, 0, B.StepLeft | B.Crouch | B.Action | B.Block, 10)), FilmMode.FromHere, 0);
        var konoko = world.Player!;
        film.Start(konoko);
        var inputs = Enumerable.Range(0, 12).Select(_ => film.Next(konoko)).ToList();
        Assert.All(inputs.Take(10), i =>
        {
            Assert.Equal((1f, 0f, true, true, false), (i.Forward, i.Right, i.Walk, i.Punch, i.Crouch));
            Assert.True(i.FaceCamera);
            Assert.Equal(0.5f + MathF.PI, i.CameraYaw, 5);
        });
        Assert.All(inputs.Skip(10), i =>
            Assert.Equal((0f, -1f, false, false, true, true, true), (i.Forward, i.Right, i.Walk, i.Punch, i.Crouch, i.Use, i.Block)));
    }

    [Fact]
    public void Films_drive_the_player_and_an_ai_through_the_controller_and_the_players_own_input_is_ignored()
    {
        var (world, _) = World("ai2_spawn thug\nplayback 0 stand\nplayback thug walk fromhere", Film("stand", Vector3.Zero, 0, 60),
            Walk());
        var konoko = world.Player!;
        var thug = world.Characters.Find(BslValue.Of("thug"))!.Fighter;
        Assert.Equal(0, thug.Facing, 5);   // fromhere: it stays at (0, 0, 50), but the facing snaps to the film's (+Z)
        for (int i = 0; i < 60; i++)
        {
            world.PlayerBrain.Input = new PlayerInput(1, 0, MathF.PI);   // she would run to +Z
            world.Step();
        }
        Assert.True(Vector3.Distance(konoko.Position, Vector3.Zero) < 0.01f, konoko.Position.ToString());
        Run(world, 60);
        Assert.True(thug.Position.Z - 50 > 10, thug.Position.ToString());
        Assert.True(MathF.Abs(thug.Position.X) < 1, thug.Position.ToString());
    }

    [Fact]
    public void At_its_end_the_film_gives_the_input_back_to_its_owner_still_locked()
    {
        var (world, _) = World("input 0\nplayback 0 walk", Walk(frames: 60));
        var konoko = world.Player!;
        for (int i = 0; i < 60; i++)
        {
            world.PlayerBrain.Input = new PlayerInput(1, 0, MathF.PI);
            world.Step();
        }
        Assert.False(world.Overrides.FilmPlaying(konoko));
        Assert.True(konoko.Position.Z > 10, konoko.Position.ToString());   // the film walked her though input is off
        for (int i = 0; i < 60; i++)
        {
            world.PlayerBrain.Input = new PlayerInput(1, 0, MathF.PI);
            world.Step();
        }
        float z = konoko.Position.Z;
        Run(world, 10);
        Assert.Equal(z, konoko.Position.Z, 3);   // her own keys are still locked: she stopped
    }

    [Fact]
    public void A_new_playback_replaces_the_running_film_and_cancels_an_envanim()
    {
        var thug = SpawnTests.Placement(2, "thug", team: CharacterTeam.TCTF);
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nchr_envanim 0 box\n}" },
            placements: new[] { LevelWorlds.Player(), thug },
            objects: LevelWorlds.Objects(animations: new[] { EnvAnimTests.Box }, films: new[] { Walk("a", 200), Walk("b", 30) })));
        world.Start();
        var konoko = world.Player!;
        Run(world, 2);
        Assert.True(konoko.Controller.Driven);
        world.Scripts.Execute("playback 0 a fromhere");
        Assert.False(konoko.Controller.Driven);
        Assert.Null(world.Overrides.For(konoko).EnvAnim);
        Run(world, 10);
        world.Scripts.Execute("playback 0 b");
        Assert.Equal("b", world.Overrides.For(konoko).Film!.Film.Name);
        Assert.Equal(0, world.Overrides.For(konoko).Film!.Frame);
        Run(world, 30);
        Assert.False(world.Overrides.FilmPlaying(konoko));
    }

    [Fact]
    public void Playback_block_sleeps_the_films_length_and_a_missing_film_warns_and_returns()
    {
        var (world, log) = World("playback_block 0 none\ndprint(\"missing\")\nplayback_block 0 long\ndprint(\"done\")",
            Film("long", Vector3.Zero, 0, 240));
        Run(world, 241);
        Assert.Equal(new[] { "missing 0", "done 240" }, log);
        Assert.Equal(0, world.Log.Errors);
        Assert.Equal(1, world.Log.MissingObjects["film none"]);
        Assert.Single(world.Log.Diagnostics, d => d.Message.Contains("no film 'none'"));
    }

    [Fact]
    public void A_missing_film_ends_an_ais_errand_and_a_knockdown_on_its_path_stops_the_film_and_restarts_the_job()
    {
        var flags = new[] { PathFollowerTests.Flag(1, 0, 400), PathFollowerTests.Flag(2, 400, 50) };
        var job = PathFollowerTests.Path("job", 1, new PathPoint(P.MoveToFlag, Flag: 1));
        var errand = PathFollowerTests.Path("errand", 2, new PathPoint(P.MoveToFlag, Flag: 2));
        var thug = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with { Job = CharacterJob.Patrol, PatrolId = 1 };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn walker\nai2_dopath walker errand\n}" },
            placements: new[] { LevelWorlds.Player(), thug }, objects: LevelWorlds.Objects(flags: flags, films: new[] { Walk("w", 300) }),
            characters: PathFollowerTests.Paths(job, errand)));
        world.Start();
        var walker = world.Characters.Find(BslValue.Of("walker"))!;
        var brain = Assert.IsType<ScriptedBrain>(walker.Brain);
        Run(world, 5);
        Assert.Equal(("errand", false), (brain.Current!.Path.Name, brain.OnJob));
        world.Scripts.Execute("playback walker nothing");
        Assert.Equal(("job", true), (brain.Current!.Path.Name, brain.OnJob));

        world.Scripts.Execute("playback walker w fromhere");
        Run(world, 5);
        Assert.True(world.Overrides.FilmPlaying(walker.Fighter));
        walker.Fighter.Controller.Play(walker.Fighter.Moves.Find("KONCOMfallen_back")!, 0);
        world.Step();
        Assert.False(world.Overrides.FilmPlaying(walker.Fighter));
        Assert.Null(walker.Fighter.Driver);
        Assert.Equal(("job", 0), (brain.Current!.Path.Name, brain.Current.Index));
    }

    [Fact]
    public void A_film_on_a_character_stops_when_it_dies()
    {
        var (world, _) = World("ai2_spawn thug\nplayback thug walk fromhere", Walk());
        var thug = world.Characters.Find(BslValue.Of("thug"))!.Fighter;
        Run(world, 10);
        world.Scripts.Execute("chr_set_health thug 0");
        world.Step();
        Assert.False(thug.Alive);
        Assert.False(world.Overrides.FilmPlaying(thug));
        Assert.Null(thug.Driver);
    }
}
