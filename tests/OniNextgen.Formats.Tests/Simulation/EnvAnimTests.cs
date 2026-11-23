using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary><c>chr_envanim</c>: a character driven by an object animation (cutscenes.md §1.2, R-OBAN).</summary>
public class EnvAnimTests
{
    /// <summary>
    /// 11 frames from (0, 20, 0) to (100, 20, 0), 10 units a frame. Its rotation (stored conjugated) turns the
    /// character's Max frame so that it faces +X.
    /// </summary>
    internal static readonly ObjectAnimation Box = new(new ObanRecord("box", ObanFlags.None, Matrix4x4.Identity, Matrix4x4.Identity, 1, 11, 0,
        new[]
        {
            new ObanKey(Quaternion.Conjugate(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2)), new Vector3(0, 20, 0), 0),
            new ObanKey(Quaternion.Conjugate(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2)), new Vector3(100, 20, 0), 10),
        }));

    private static (LevelWorld World, List<string> Log) World(string main)
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" },
            objects: LevelWorlds.Objects(animations: new[] { Box })));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        return (world, log);
    }

    [Fact]
    public void Chr_envanim_drives_the_character_from_frame_2_one_frame_a_tick_and_ends_before_the_last()
    {
        var (world, _) = World("");
        var konoko = world.Player!;
        konoko.Controller.SetFacing(1);
        world.Scripts.Execute("chr_envanim 0 box");
        Assert.True(konoko.Controller.Driven);
        Assert.False(konoko.Collides);
        var xs = new List<float>();
        for (int i = 0; i < 12; i++)
        {
            world.Step();
            if (!konoko.Controller.Driven) continue;
            xs.Add(konoko.Position.X);
            Assert.Equal(MathF.PI / 2, konoko.Facing, 3);   // the body turns with the animation
        }
        Assert.Equal(new float[] { 20, 30, 40, 50, 60, 70, 80, 90 }, xs.Select(x => MathF.Round(x, 3)));
        Assert.False(konoko.Controller.Driven);   // frame 10, the last, is not applied
        Assert.Equal(1, konoko.Facing, 3);        // [L] her own facing comes back
        Assert.Equal(90, konoko.Position.X, 3);
    }

    [Fact]
    public void The_feet_are_the_frames_point_less_the_pelvis_height_and_norotation_faces_the_identity()
    {
        // Playtest 1 (Konoko faced the wrong way in level 1's crane booth, OutroKonokoBox01 norotation): with norotation
        // the body's base is the matrix's translation alone [L], so she faces 0 whatever her own facing (157.6° after
        // her walk there), and gets her own facing back afterwards; a chained animation keeps the first one's.
        var (world, _) = World("");
        var konoko = world.Player!;
        konoko.Controller.SetFacing(2.75f);
        world.Scripts.Execute("chr_envanim 0 box norotation");
        world.Step();
        Assert.Equal(20 - konoko.Controller.PelvisHeight, konoko.Position.Y, 3);
        Assert.Equal(0, konoko.Facing, 4);
        world.Scripts.Execute("chr_envanim 0 box");
        world.Step();
        Assert.Equal(MathF.PI / 2, konoko.Facing, 3);
        world.Scripts.Execute("chr_envanim_stop 0");
        Assert.Equal(2.75f, konoko.Facing, 4);
    }

    /// <summary>11 frames down a shaft from (0, 1000, 0) to (0, 800, 0): an elevator ride that ends high over the floor.</summary>
    internal static readonly ObjectAnimation Lift = new(new ObanRecord("lift", ObanFlags.None, Matrix4x4.Identity, Matrix4x4.Identity, 1, 11, 0,
        new[]
        {
            new ObanKey(Quaternion.Identity, new Vector3(0, 1000, 0), 0),
            new ObanKey(Quaternion.Identity, new Vector3(0, 800, 0), 10),
        }));

    private static LevelWorld LiftWorld()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\n}" },
            objects: LevelWorlds.Objects(animations: new[] { Lift })));
        world.Start();
        return world;
    }

    [Fact]
    public void A_non_colliding_character_stays_where_its_envanim_ends_until_its_collision_is_back()
    {
        // R-EnvAnimHold (play-through, AE level 9's first elevator: "after the elevator cutscene the game returns to the
        // start of the level"): Muro's cutscene sets chr_nocollision 0 1, rides Elev1KonBox01 (401 frames) down the shaft to
        // 850 and shows Muro for some 1300 ticks before Elev1KonBox02; released at the ride's end she fell 630 units down the
        // empty shaft and the fall killed her. A character the scripts made non-colliding stays where the animation left it:
        // let go, as in the original, but gravity does not pull her (R-NoCollision [L]; R-EnvAnimHold kept her driven).
        var world = LiftWorld();
        var konoko = world.Player!;
        world.Scripts.Execute("chr_nocollision 0 1");
        world.Scripts.Execute("chr_envanim 0 lift norotation");
        for (int i = 0; i < 10; i++) world.Step();
        float held = konoko.Position.Y;
        Assert.InRange(held, 700, 900);
        for (int i = 0; i < 600; i++) world.Step();
        Assert.True(konoko.Alive);
        Assert.Equal(200, konoko.Health);
        Assert.Equal(held, konoko.Position.Y, 3);
        Assert.False(konoko.Controller.Driven);   // the animation has let her go
        Assert.Null(world.Overrides.For(konoko).EnvAnim);
        Assert.False(world.Overrides.EnvAnimBusy(world.Characters.Of(konoko)!));

        // Her collision back, gravity pulls her again and she falls (here to her death: nothing was under her).
        world.Scripts.Execute("chr_nocollision 0 0");
        world.Step();
        for (int i = 0; i < 30; i++) world.Step();
        Assert.True(konoko.Position.Y < held - 10);
    }

    [Fact]
    public void A_held_character_is_taken_by_the_next_envanim_a_film_or_chr_envanim_stop()
    {
        var world = LiftWorld();
        var konoko = world.Player!;
        konoko.Controller.SetFacing(1);
        world.Scripts.Execute("chr_nocollision 0 1");
        world.Scripts.Execute("chr_envanim 0 lift norotation");
        for (int i = 0; i < 40; i++) world.Step();
        world.Scripts.Execute("chr_envanim 0 lift norotation");   // a chained ride starts from its own frame 2
        world.Step();
        Assert.Equal(1000 - 2 * 20 - konoko.Controller.PelvisHeight, konoko.Position.Y, 2);
        Assert.Equal(0, konoko.Facing, 4);
        for (int i = 0; i < 40; i++) world.Step();
        world.Scripts.Execute("chr_envanim_stop 0");
        Assert.False(konoko.Controller.Driven);
        Assert.Equal(1, konoko.Facing, 4);   // the facing from before the first ride
    }

    [Fact]
    public void Chr_envanim_block_waits_for_the_last_frame_and_chr_envanim_stop_ends_it()
    {
        var (world, log) = World("chr_envanim 0 box\nchr_envanim_block 0 box\ndprint(\"again\")");
        for (int i = 0; i < 12 && log.Count == 0; i++) world.Step();
        Assert.Equal(new[] { "again 8" }, log);   // frame 2 + 8 ticks = 10, the last
        Assert.Equal(3, world.Overrides.For(world.Player!).EnvAnim!.Frame);   // the new one started at 2 and ran a frame

        world.Scripts.Execute("chr_envanim_stop 0");
        Assert.Null(world.Overrides.For(world.Player!).EnvAnim);
        Assert.False(world.Player!.Controller.Driven);
        world.Scripts.Execute("chr_envanim 0 nothing");
        Assert.Equal(1, world.Log.MissingObjects["object animation nothing"]);
        Assert.Equal(0, world.Log.Errors);
    }
}
