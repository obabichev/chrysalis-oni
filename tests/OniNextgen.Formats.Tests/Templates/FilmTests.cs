using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class FilmTests
{
    [Fact]
    public void Reads_the_start_pose_and_the_sparse_records()
    {
        var keys = new[]
        {
            new FilmKey(0, 0, FilmButtons.None, 0),
            new FilmKey(0, 0, FilmButtons.Walk, 6),
            new FilmKey(0, 0.25f, FilmButtons.Forward | FilmButtons.Walk, 83),
            new FilmKey(-7.5f, 22.5f, FilmButtons.Fire3 | FilmButtons.Escape | FilmButtons.Block, 90),
        };
        var b = new DatFileBuilder();
        b.AddPlaceholder("TRAM", "TRAMSTRIKEstartle_rt");
        b.Add("FILM", "FILMOutroTest", AnimationObjectPayloads.Film(new Vector3(48, 100, 309.5f), 2.89f, 3.11f, 0.5f,
            -0.04296875f, 223, Link.Encode(0), 0, keys));
        var file = InstanceFile.Parse("level1_Final.dat", b.Build());
        using var files = new LevelFiles(file, file);

        var film = Film.Read(new InstanceRef(file, 1), files);

        Assert.Equal(("OutroTest", new Vector3(48, 100, 309.5f), 223), (film.Name, film.Position, film.FrameCount));
        Assert.Equal((2.89f, 3.11f, 0.5f, -0.04296875f), (film.Facing, film.DesiredFacing, film.AimLeftRight, film.AimUpDown));
        Assert.Equal(("TRAMSTRIKEstartle_rt", (string?)null), (film.Special1, film.Special2));
        Assert.Equal(keys, film.Keys);
        Assert.Equal(0x100200000UL, (ulong)film.Keys[2].Keys);
        Assert.Equal((1UL << 40) | (1UL << 31) | 1UL, (ulong)film.Keys[3].Keys);
    }
}
