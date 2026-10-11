using System.Buffers.Binary;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Container;

public class InstanceFileTests
{
    private static (DatFileBuilder Builder, byte[] Payload) ThreeInstances()
    {
        var b = new DatFileBuilder();
        var payload = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 };
        b.Add("TXMP", "TXMPfoo", payload);
        b.Add("PNTA", null, new byte[4]);
        b.AddPlaceholder("ONCC", "ONCCbar");
        return (b, payload);
    }

    [Fact]
    public void Parses_tags_names_and_flags()
    {
        var file = InstanceFile.Parse("test.dat", ThreeInstances().Builder.Build());

        Assert.Equal(3, file.Instances.Count);
        Assert.Equal(new[] { "TXMP", "PNTA", "ONCC" }, file.Instances.Select(d => d.Tag.ToString()));
        Assert.Equal(new[] { "TXMPfoo", null, "ONCCbar" }, file.Instances.Select(d => d.Name));
        Assert.True(file.Instances[2].IsPlaceholder);
        Assert.False(file.Instances[0].IsPlaceholder);
    }

    [Fact]
    public void GetData_returns_instance_header_followed_by_payload()
    {
        var (builder, payload) = ThreeInstances();
        var file = InstanceFile.Parse("test.dat", builder.Build());

        var data = file.GetData(0);
        Assert.Equal(8 + payload.Length, data.Length);
        Assert.Equal(Link.Encode(0), BinaryPrimitives.ReadInt32LittleEndian(data));
        Assert.Equal(payload, data[8..].ToArray());
    }

    [Fact]
    public void Placeholder_has_no_data() =>
        Assert.True(InstanceFile.Parse("test.dat", ThreeInstances().Builder.Build()).GetData(2).IsEmpty);

    [Fact]
    public void TryFind_finds_named_instances_but_not_placeholders()
    {
        var file = InstanceFile.Parse("test.dat", ThreeInstances().Builder.Build());

        Assert.True(file.TryFind("TXMPfoo", out int index));
        Assert.Equal(0, index);
        Assert.False(file.TryFind("ONCCbar", out _));
    }

    [Fact]
    public void Rejects_wrong_template_checksum()
    {
        var b = ThreeInstances().Builder;
        b.TemplateChecksum = 0x123;
        var ex = Assert.Throws<OniFormatException>(() => InstanceFile.Parse("level9_Final.dat", b.Build()));
        Assert.StartsWith("level9_Final.dat @0x0: unsupported template checksum", ex.Message);
    }

    [Fact]
    public void Rejects_wrong_version()
    {
        var b = ThreeInstances().Builder;
        b.Version = 0x56523330;
        var ex = Assert.Throws<OniFormatException>(() => InstanceFile.Parse("x.dat", b.Build()));
        Assert.Contains("unsupported version", ex.Message);
    }

    [Fact]
    public void Rejects_truncated_file()
    {
        var bytes = ThreeInstances().Builder.Build()[..0x20];
        var ex = Assert.Throws<OniFormatException>(() => InstanceFile.Parse("x.dat", bytes));
        Assert.Contains("too small", ex.Message);
    }

    [Fact]
    public void Rejects_instance_data_outside_data_table()
    {
        var bytes = ThreeInstances().Builder.Build();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x40 + 12), 0x7FFFFF00); // size of instance 0
        var ex = Assert.Throws<OniFormatException>(() => InstanceFile.Parse("x.dat", bytes));
        Assert.StartsWith("x.dat #0 TXMP", ex.Message);
    }

    [Fact]
    public void Rejects_name_offset_outside_name_table()
    {
        var bytes = ThreeInstances().Builder.Build();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x40 + 8), 0x100000); // name offset of instance 0
        var ex = Assert.Throws<OniFormatException>(() => InstanceFile.Parse("x.dat", bytes));
        Assert.Contains("name offset", ex.Message);
    }

    [Fact]
    public void RawFile_reads_ranges_and_rejects_reads_past_the_end()
    {
        using var raw = RawFile.FromBytes("x.raw", new byte[] { 10, 20, 30, 40 });
        Assert.Equal(new byte[] { 20, 30 }, raw.Read(1, 2));
        var ex = Assert.Throws<OniFormatException>(() => raw.Read(3, 2));
        Assert.StartsWith("x.raw @0x3:", ex.Message);
    }

    [Fact]
    public void Open_disposes_the_raw_handle_when_the_dat_is_corrupt()
    {
        using var dir = new TempDir();
        var dat = dir.Write("bad.dat", new byte[100]);
        dir.Write("bad.raw", new byte[16]);
        RawFile? opened = null;

        Assert.Throws<OniFormatException>(() => InstanceFile.Open(dat, r => opened = r));

        Assert.NotNull(opened);
        Assert.Throws<ObjectDisposedException>(() => opened!.Read(0, 4));
    }

    [Fact]
    public void Open_finds_the_raw_file_case_insensitively()
    {
        using var dir = new TempDir();
        var dat = dir.Write("LEVEL1_FINAL.DAT", new DatFileBuilder().Build());
        dir.Write("LEVEL1_FINAL.RAW", new byte[] { 1, 2, 3, 4 });

        using var file = InstanceFile.Open(dat);

        Assert.NotNull(file.Raw);
        Assert.Equal(new byte[] { 2, 3 }, file.Raw!.Read(1, 2));
    }
}
