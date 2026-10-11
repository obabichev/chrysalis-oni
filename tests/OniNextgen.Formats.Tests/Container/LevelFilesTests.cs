using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Container;

public class LevelFilesTests
{
    // level: 0 TXMA (links to 1, 2, 3), 1 TXMPlocal, 2 placeholder TXMPshared, 3 placeholder TXMPmissing
    // globals: 0 TXMPshared, 1 placeholder TXMPlocal (level0 placeholder that lives in the level)
    private static LevelFiles Create()
    {
        var level = new DatFileBuilder();
        level.Add("TXMA", null, new PayloadWriter().At(0x1C).Int32(3)
            .Int32(Link.Encode(1)).Int32(Link.Encode(2)).Int32(Link.Encode(3)).ToArray());
        level.Add("TXMP", "TXMPlocal", new byte[8]);
        level.AddPlaceholder("TXMP", "TXMPshared");
        level.AddPlaceholder("TXMP", "TXMPmissing");

        var globals = new DatFileBuilder();
        globals.Add("TXMP", "TXMPshared", new byte[8]);
        globals.AddPlaceholder("TXMP", "TXMPlocal");

        return new LevelFiles(InstanceFile.Parse("level1_Final.dat", level.Build()),
            InstanceFile.Parse("level0_Final.dat", globals.Build()));
    }

    [Fact]
    public void Zero_link_resolves_to_null()
    {
        var files = Create();
        Assert.Null(files.Resolve(new InstanceRef(files.Level, 0), 0));
    }

    [Fact]
    public void Link_to_regular_instance_resolves_in_same_file()
    {
        var files = Create();
        var target = files.Resolve(new InstanceRef(files.Level, 0), Link.Encode(1));
        Assert.Equal(new InstanceRef(files.Level, 1), target);
    }

    [Fact]
    public void Placeholder_resolves_by_name_in_globals()
    {
        var files = Create();
        var target = files.Resolve(new InstanceRef(files.Level, 0), Link.Encode(2));
        Assert.Equal(new InstanceRef(files.Globals, 0), target);
    }

    [Fact]
    public void Placeholder_in_globals_resolves_against_the_level()
    {
        var files = Create();
        var target = files.ResolvePlaceholder(new InstanceRef(files.Globals, 1));
        Assert.Equal(new InstanceRef(files.Level, 1), target);
    }

    [Fact]
    public void Unresolved_placeholder_returns_null_and_records_its_name()
    {
        var files = Create();
        var unresolved = new List<string>();
        Assert.Null(files.Resolve(new InstanceRef(files.Level, 0), Link.Encode(3), unresolved));
        Assert.Equal(new[] { "TXMPmissing" }, unresolved);
    }

    [Fact]
    public void LinkedDescriptor_returns_the_placeholder_itself()
    {
        var files = Create();
        Assert.Equal("TXMPmissing", files.LinkedDescriptor(new InstanceRef(files.Level, 0), Link.Encode(3))?.Name);
    }

    [Fact]
    public void Out_of_range_link_throws_with_context()
    {
        var files = Create();
        var ex = Assert.Throws<OniFormatException>(() => files.Resolve(new InstanceRef(files.Level, 0), Link.Encode(99)));
        Assert.StartsWith("level1_Final.dat #0 TXMA", ex.Message);
        Assert.Contains("#99", ex.Message);
    }

    [Fact]
    public void Malformed_link_throws()
    {
        var files = Create();
        Assert.Throws<OniFormatException>(() => files.Resolve(new InstanceRef(files.Level, 0), 0x0102));
    }
}
