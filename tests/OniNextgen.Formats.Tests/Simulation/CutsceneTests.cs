using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Cutscene state, the letterbox and the portrait inserts (R-CUTSCENE, R-INSERTS, R-SYNC; cutscenes.md §4.1–§4.4, §4.6, §8).</summary>
public class CutsceneTests
{
    /// <summary>
    /// The player (armed with a drawn pistol) and <c>thug</c> (Syndicate, spawned by <c>main</c> 20 units in front of her);
    /// <c>main</c> runs <paramref name="main"/>; <c>dprint</c> lines with their tick. Started.
    /// </summary>
    internal static (LevelWorld World, List<string> Log) World(string main, string functions = "")
    {
        var thug = SpawnTests.Placement(2, "thug") with { Position = new Vector3(0, 0, 20) };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\nai2_spawn thug\n{main}\n}}\n{functions}" },
            placements: new[] { LevelWorlds.Player(), thug }, sounds: DialogueTests.Library(), text: TextStateTests.Text()));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    private static Fighter Arm(LevelWorld world)
    {
        var player = world.Player!;
        player.Arm(new Weapon(WeaponClasses.Pistol(), 10));
        return player;
    }

    private static ScriptedBrain Thug(LevelWorld world) => (ScriptedBrain)world.Characters.Find(BslValue.Of("thug"))!.Brain;

    [Fact]
    public void Begin_cutscene_takes_input_holsters_her_weapon_makes_ai_passive_and_starts_the_letterbox()
    {
        var (world, _) = World("sleep 5\nbegin_cutscene");
        var player = Arm(world);
        Run(world, 5);
        Assert.True(player.Armed);
        Run(world, 1);
        var cutscene = world.Cutscene;
        Assert.True(cutscene.InCutscene);
        Assert.True(cutscene.LetterboxOn);
        Assert.True(world.Letterbox);
        Assert.True(cutscene.HudHidden);
        Assert.False(world.InputLock.InputEnabled);
        Assert.True(player.Holstered);
        Assert.True(player.HolsterForced);
        Assert.True(world.AiPassive);
        Assert.True(world.AllPassive);   // the same switch as the scripts' ai2_allpassive
        Run(world, 1);
        Assert.Equal("passive", Thug(world).Activity);
    }

    [Fact]
    public void End_cutscene_gives_input_back_ends_passivity_clears_inserts_and_subtitles_and_draws_the_weapon()
    {
        var (world, _) = World("sleep 2\nbegin_cutscene\ncinematic_start(KONnametag, 180, 180, 19, 7, 20, false)\n" +
                               "sound_dialog_play c00_01_10griffin\nsleep 10\nend_cutscene");
        var player = Arm(world);
        Run(world, 3);
        Assert.Single(world.Cutscene.Inserts);
        Run(world, 10);
        var cutscene = world.Cutscene;
        Assert.False(cutscene.InCutscene);
        Assert.False(cutscene.LetterboxOn);
        Assert.False(world.Letterbox);
        Assert.False(cutscene.HudHidden);
        Assert.True(cutscene.Letterbox > 0);   // the bars slide out
        Assert.True(world.InputLock.InputEnabled);
        Assert.False(world.AiPassive);
        Assert.Empty(cutscene.Inserts);
        Assert.Null(world.Text.Subtitle);
        Assert.True(player.Armed);
        Assert.False(player.HolsterForced);
    }

    [Fact]
    public void Begin_and_end_cutscene_set_and_clear_the_scripts_allpassive_switch()
    {
        // One switch (B3, level-completion.md): power's intro says begin_cutscene does a silent ai2_allpassive 1, and
        // compound's intro turns it off inside the cutscene, on again before end_cutscene, and expects its AIs to fight.
        var (world, _) = World("begin_cutscene\nai2_allpassive 0\nsleep 2\nai2_allpassive 1\nsleep 2\nend_cutscene");
        Run(world, 1);
        Assert.False(world.AiPassive);   // ai2_allpassive 0 inside the cutscene lets the AIs act
        Run(world, 2);
        Assert.True(world.AiPassive);
        Run(world, 2);
        Assert.False(world.AllPassive);   // end_cutscene ends it, whoever set it
        Assert.False(world.AiPassive);
    }

    [Fact]
    public void Flags_keep_the_weapon_the_ai_and_the_animation_and_an_unknown_flag_warns()
    {
        var (world, _) = World("sleep 1\nbegin_cutscene weapon ai jello nosync bogus");
        var player = Arm(world);
        Run(world, 2);
        Assert.Equal(CutsceneFlags.Weapon | CutsceneFlags.Ai | CutsceneFlags.Jello | CutsceneFlags.NoSync, world.Cutscene.Flags);
        Assert.True(player.Armed);
        Assert.False(world.AiPassive);
        Assert.False(world.InputLock.InputEnabled);
        Assert.Contains(world.Log.Diagnostics, d => d.Message.Contains("bogus"));
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Begin_cutscene_ends_fight_mode_and_stands_her_still()
    {
        var (world, _) = World("sleep 20\nbegin_cutscene");
        var player = world.Player!;
        world.PlayerBrain.Input = new PlayerInput(1, 0, 0);
        Run(world, 20);
        Assert.True(player.Controller.Momentum.Length() > 0 || player.Controller.Velocity.Length() > 0);
        Run(world, 1);
        Assert.Equal(AnimationType.Stand, player.Controller.Animation.Type);
        Assert.Equal(Vector2.Zero, player.Controller.Momentum);
        Assert.False(player.InCombat);
    }

    /// <summary>
    /// R-CutsceneGetUp (play-through 1, level 4's end: "as the door opens and the cutscene starts, she fell over"):
    /// knocked down (a knockdown, a blow-up, a throw, or already lying) when a cutscene begins, she is not snapped into
    /// her lying loop (the fallen pose is typed Stand) to lie there through the cutscene: she gets up and stands.
    /// </summary>
    [Theory]
    [InlineData(AnimationType.KnockdownHead, 1)]
    [InlineData(AnimationType.KnockdownHead, 10)]
    [InlineData(AnimationType.KnockdownBodyBehind, 4)]
    [InlineData(AnimationType.Blownup, 4)]
    [InlineData(AnimationType.Thrown1, 4)]
    [InlineData(AnimationType.Thrown2, 4)]
    public void Begin_cutscene_gets_her_up_when_she_is_knocked_down(AnimationType knockdown, int ticksDown)
    {
        var (world, _) = World($"sleep {ticksDown + 1}\nbegin_cutscene");
        var c = world.Player!.Controller;
        var fall = c.Moves.Animations.First(a => a.Type == knockdown && a.FromState == AnimationState.Standing);
        Run(world, 1);
        c.Play(fall, 0);
        Run(world, ticksDown);
        Assert.Equal(fall, c.Animation);
        Run(world, 1);   // begin_cutscene
        Assert.True(world.Cutscene.InCutscene);
        Assert.NotEqual(CharacterController.StateGroup.Fallen, CharacterController.Group(c.Animation.ToState));
        Run(world, 120);
        Assert.Equal(AnimationState.Standing, c.State);
        Assert.Equal(Stance.Standing, Reactions.StanceOf(c));
    }

    /// <summary>
    /// R-CutsceneStand (play-through 2, AE level 9's first elevator: "Konoko lies in the lift instead of standing, a bit in
    /// the air"; her log: <c>KONOKOrun_lt -> KONCOMfallen_back</c>, alive, not knocked down). Running in combat mode when
    /// a cutscene begins: no Stand leads out of a run, and the forced stand's fallback (R-Hole-Type: the type's own loop,
    /// from any state) drew among the Combat Stand loops, which include the lying loops <c>KONCOMfallen_back</c>/<c>_front</c>
    /// (from = to = a fallen state); she lay through the cutscene. Each start offset draws other random numbers.
    /// </summary>
    [Theory]
    [InlineData(40)]
    [InlineData(41)]
    [InlineData(42)]
    [InlineData(43)]
    [InlineData(44)]
    [InlineData(45)]
    [InlineData(46)]
    [InlineData(47)]
    public void Begin_cutscene_stands_her_up_from_a_run_in_combat_mode(int ticks)
    {
        var (world, _) = World($"sleep {ticks}\nbegin_cutscene");
        var her = world.Player!;
        var c = her.Controller;
        world.PlayerBrain.Input = new PlayerInput(1, 0, 0);
        for (int i = 0; i < ticks; i++)
        {
            her.EnterCombat();
            world.Step();
        }
        Assert.Equal(CharacterController.StateGroup.Running, CharacterController.Group(c.State));
        Assert.True((c.Varient & AnimationVarient.Combat) != 0);
        world.Step();   // begin_cutscene
        Assert.True(world.Cutscene.InCutscene);
        Assert.Equal(AnimationState.Standing, c.Animation.ToState);
        Run(world, 60);
        Assert.Equal(AnimationState.Standing, c.State);
        Assert.Equal(Stance.Standing, Reactions.StanceOf(c));
    }

    /// <summary>
    /// R-CutsceneStand: knocked down in the air (R-AirKD: she flails and the landing would be the knockdown) when a
    /// cutscene begins, she lands on her feet and stands instead of landing in the knockdown and lying through it.
    /// </summary>
    [Fact]
    public void Begin_cutscene_drops_a_knockdown_waiting_for_her_landing()
    {
        var (world, _) = World("sleep 20\nbegin_cutscene");
        var her = world.Player!;
        var c = her.Controller;
        c.Teleport(new Vector3(0, 30, 0));
        Run(world, 5);
        Assert.False(c.OnFloor);
        c.LandAs = (AnimationType.KnockdownHead, AnimationState.Standing);
        c.Flail();
        Run(world, 16);   // begin_cutscene, still in the air
        Assert.True(world.Cutscene.InCutscene);
        Assert.False(c.OnFloor);
        Assert.Null(c.LandAs);
        for (int i = 0; i < 200 && !c.OnFloor; i++) world.Step();
        Assert.True(c.OnFloor);
        Run(world, 120);
        Assert.Equal(AnimationState.Standing, c.State);
        Assert.Equal(Stance.Standing, Reactions.StanceOf(c));
    }

    /// <summary>R-CutsceneStand: getting up when a cutscene begins, she stands.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    public void Begin_cutscene_stands_her_mid_getup(int ticksUp)
    {
        var (world, _) = World($"sleep {ticksUp + 1}\nbegin_cutscene");
        var c = world.Player!.Controller;
        Run(world, 1);
        c.Play(c.Moves.Animations.First(a => a.Type == AnimationType.Run && a.FromState == AnimationState.FallenBack), 0);
        Run(world, ticksUp);
        Run(world, 1);   // begin_cutscene
        Assert.True(world.Cutscene.InCutscene);
        Run(world, 60);
        Assert.Equal(AnimationState.Standing, c.State);
        Assert.Equal(Stance.Standing, Reactions.StanceOf(c));
    }

    [Fact]
    public void Begin_cutscene_gets_her_up_from_lying_on_the_floor()
    {
        var (world, _) = World("sleep 3\nbegin_cutscene");
        var c = world.Player!.Controller;
        Run(world, 1);
        c.Play(c.Moves.Animations.First(a => a.Type == AnimationType.KnockdownHead && a.FromState == AnimationState.Standing), 0);
        Run(world, 2);
        c.Play(c.Moves.Animations.First(a => a.Type == AnimationType.Stand && a.FromState == AnimationState.FallenBack), 0);
        Run(world, 1);
        Run(world, 120);
        Assert.Equal(AnimationState.Standing, c.State);
    }

    [Fact]
    public void Begin_cutscene_leaves_a_dead_player_where_she_fell()
    {
        var (world, _) = World("sleep 40\nbegin_cutscene");
        var her = world.Player!;
        Run(world, 1);
        her.TakeScriptDamage(her.Health);
        Assert.False(her.Alive);
        Run(world, 39);
        var lying = her.Controller.Animation;
        Run(world, 1);   // begin_cutscene
        Assert.Equal(lying, her.Controller.Animation);
        Run(world, 120);
        Assert.Equal(CharacterController.StateGroup.Fallen, CharacterController.Group(her.Controller.State));
    }

    [Fact]
    public void The_letterbox_slides_in_over_60_ticks_to_75_of_480_and_the_hud_hides_from_its_first_tick()
    {
        var (world, _) = World("letterbox 1\nsleep 100\nletterbox 0");
        var cutscene = world.Cutscene;
        Assert.True(cutscene.HudHidden);
        Assert.True(world.Letterbox);
        Assert.False(cutscene.InCutscene);
        Assert.True(world.InputLock.InputEnabled);   // the bars alone take nothing
        Run(world, 30);
        Assert.Equal(0.5f, cutscene.Letterbox, 4);
        Run(world, 30);
        Assert.Equal(1f, cutscene.Letterbox, 4);
        Assert.Equal(75f / 480, Cutscene.LetterboxHeight, 6);
        Run(world, 41);   // tick 100: letterbox 0
        Assert.False(cutscene.HudHidden);
        Assert.False(world.Letterbox);
        Assert.True(cutscene.Letterbox < 1);
        Run(world, 59);
        Assert.Equal(0f, cutscene.Letterbox, 4);
    }

    [Fact]
    public void A_portrait_flies_in_from_its_start_code_to_its_end_and_a_stop_flies_it_out_and_deletes_it()
    {
        var (world, _) = World("cinematic_start(KONnametag, 180, 180, 19, 7, 20, false)\nsleep 20\n" +
                               "cinematic_stop(KONnametag, 19, 20)\ncinematic_start(GRIFnametag, 180, 180, 16, 3, 15, true)");
        var cutscene = world.Cutscene;
        var insert = Assert.Single(cutscene.Inserts);
        // Code 19: right edge pushed off-screen (−20 − 180), bottom above the subtitles (728 − 65 − 180); code 7: bottom left.
        Assert.Equal(new Vector2(-200, 483), insert.Position);
        Assert.Equal(new Vector2(180, 180), insert.Size);
        Assert.Equal((19, 7, 20f, false, false), (insert.From, insert.To, insert.Speed, insert.Mirror, insert.Leaving));
        Run(world, 1);
        Assert.Equal(new Vector2(-180, 483), cutscene.Inserts[0].Position);
        Run(world, 10);   // 11 steps of 20 px
        Assert.Equal(new Vector2(20, 483), cutscene.Inserts[0].Position);
        Run(world, 1);
        Assert.Equal(new Vector2(20, 483), cutscene.Inserts[0].Position);
        Run(world, 9);   // tick 20: the stop and a second insert
        Assert.Equal(2, cutscene.Inserts.Count);
        var leaving = cutscene.Inserts[0];
        Assert.True(leaving.Leaving);
        Assert.Equal((7, 19), (leaving.From, leaving.To));
        Assert.Equal(new Vector2(0, 483), leaving.Position);   // the first step out
        var griffin = cutscene.Inserts[1];
        Assert.True(griffin.Mirror);
        // Code 16: top left pushed off the right edge (1024 + 20); code 3: top right (1024 − 20 − 180).
        Assert.Equal(new Vector2(1024 + 20 - 15, 65), griffin.Position);
        Run(world, 11);
        Assert.Single(cutscene.Inserts);   // the leaving one arrived and is gone
        Assert.Equal("GRIFnametag", cutscene.Inserts[0].Texture);
    }

    /// <summary>
    /// R-INSERTS-FIT: every resting on-screen code keeps a 180 × 180 insert square and wholly inside the window.
    /// </summary>
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(1024, 768)]
    [InlineData(800, 1000)]   // a tall window: the width scale is the smaller
    [InlineData(2560, 1080)]  // ultrawide
    public void A_resting_portrait_keeps_its_aspect_and_stays_inside_the_window(int width, int height)
    {
        var window = new Vector2(width, height);
        for (int code = 1; code <= InsertLayout.LastOnScreenCode; code++)
        {
            var (world, _) = World($"cinematic_start(KONnametag, 180, 180, {code}, {code}, 20, false)");
            Run(world, 1);
            var insert = Assert.Single(world.Cutscene.Inserts);
            Assert.True(insert.Arrived);
            var (at, size) = InsertLayout.Place(insert, new Vector2(180, 180), window);
            Assert.Equal(size.X, size.Y, 3);
            Assert.Equal(180 * MathF.Min(width / 1024f, height / 768f), size.X, 3);
            Assert.True(at.X >= 0 && at.Y >= 0 && at.X + size.X <= width + 1e-3f && at.Y + size.Y <= height + 1e-3f,
                $"code {code} at {at} size {size} in {window}");
        }
    }

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(1024, 768)]
    [InlineData(800, 600)]
    [InlineData(3440, 1440)]
    [InlineData(640, 360)]
    public void A_resting_portrait_leaves_room_for_its_frame_at_every_code(int width, int height)
    {
        // R-InsertFrame: the frame (here 12 window pixels all round) stays on screen as well as the picture.
        const float frame = 12;
        var window = new Vector2(width, height);
        for (int code = 1; code <= InsertLayout.LastOnScreenCode; code++)
        {
            var (world, _) = World($"cinematic_start(KONnametag, 180, 180, {code}, {code}, 20, false)");
            Run(world, 1);
            var (at, size) = InsertLayout.Place(Assert.Single(world.Cutscene.Inserts), new Vector2(180, 180), window, frame);
            Assert.True(at.X >= frame && at.Y >= frame && at.X + size.X + frame <= width + 1e-3f && at.Y + size.Y + frame <= height + 1e-3f,
                $"code {code} at {at} size {size} in {window}");
        }
    }

    [Fact]
    public void A_texture_sized_portrait_lands_where_its_real_size_puts_it_without_a_pop()
    {
        // −1: the codes place it as if it had no size; its 256-pixel texture is shifted along the whole path to where
        // the bottom-right code puts a 256-pixel insert (1004 − 256, 663 − 256), so the fly-in's last steps meet it.
        var (world, _) = World("cinematic_start(KONnametag, -1, -1, 19, 9, 20, false)");
        var window = new Vector2(1024, 768);
        var tex = new Vector2(256, 256);
        var path = new List<Vector2>();
        for (int i = 0; i < 80 && !(world.Cutscene.Inserts[0].Arrived); i++)
        {
            Run(world, 1);
            path.Add(InsertLayout.Place(world.Cutscene.Inserts[0], tex, window).Position);
        }
        Assert.True(world.Cutscene.Inserts[0].Arrived);
        Assert.Equal(new Vector2(1004 - 256, 663 - 256), path[^1]);
        for (int i = 1; i < path.Count; i++)
            Assert.True(Vector2.Distance(path[i - 1], path[i]) <= 20.01f, $"pop at step {i}");
        Assert.True(path[0].X < 0);   // it came in from the left edge
    }

    [Fact]
    public void Bad_portrait_arguments_show_nothing()
    {
        var (world, _) = World("cinematic_start(KONnametag, 180, 180, 26, 7, 20, false)\n" +
                               "cinematic_start(KONnametag, 180, 180, 19, 7, 0, false)\ncinematic_stop(nobody, 3, 20)");
        Run(world, 1);
        Assert.Empty(world.Cutscene.Inserts);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Cutscene_sync_is_accepted_with_any_argument_and_does_nothing()
    {
        var (world, log) = World("cutscene_sync mark\ncutscene_sync on\ncutscene_sync off\ncutscene_sync\ndprint(\"ok\")");
        var before = world.StateHash();
        Assert.Equal(new[] { "ok 0" }, log);
        Assert.Equal(0, world.Log.Errors);
        Assert.Empty(world.Log.StubsUsed);
        var (other, _) = World("dprint(\"ok\")");
        Assert.Equal(other.StateHash(), before);
    }

    [Theory]
    [InlineData("begin_cutscene")]
    [InlineData("input 0")]
    public void No_blow_or_shot_hurts_her_without_control_but_scripts_and_falls_still_may(string lockCommand)
    {
        var (world, _) = World("");
        world.Step();
        var her = world.Player!;
        her.Inventory.Shields = 20;
        var shot = new ShotDamage(null, "test", 10, 0, 0, ParticleDamageType.Normal, Vector3.UnitZ);
        world.Scripts.Execute(lockCommand);
        int health = her.Health;
        her.TakeShot(shot);
        Assert.Equal(health, her.Health);
        Assert.Equal(20, her.Inventory.Shields);
        her.TakeScriptDamage(3);
        Assert.Equal(health - 3, her.Health);
        world.Scripts.Execute(lockCommand.StartsWith("begin") ? "end_cutscene" : "input 1");
        her.Inventory.Shields = 0;
        her.TakeShot(shot);
        Assert.True(her.Health < health - 3, "hurt again once she has control");
    }

}
