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
