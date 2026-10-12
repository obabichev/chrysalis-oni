using OniNextgen.Formats.Tests.Support;
using OniNextgen.Tools;

namespace OniNextgen.Formats.Tests.Tools;

public class CliTests
{
    private static string Run(TempDir dir, params string[] args)
    {
        var output = new StringWriter();
        Assert.Equal(0, Cli.Run(new[] { "--data", dir.Path }.Concat(args).ToArray(), output));
        return output.ToString();
    }

    private static TempDir Synthetic()
    {
        var dir = new TempDir();
        SyntheticLevel.Write(dir.Path);
        return dir;
    }

    [Fact]
    public void Info_prints_none_for_a_zero_TXMA_link()
    {
        using var dir = new TempDir();
        var globals = new DatFileBuilder();
        globals.Add("TXMA", null, new PayloadWriter().At(0x1C).Int32(1).Int32(0).ToArray());
        dir.Write("level0_Final.dat", globals.Build());
        Assert.Contains("(none)", Run(dir, "info", "0", "#0"));
    }

    [Fact]
    public void List_prints_counts_per_tag_with_placeholders()
    {
        using var dir = Synthetic();
        var text = Run(dir, "list", "1");
        Assert.Matches(@"TXMP +1 \(\+2 placeholders\)", text);
        Assert.Contains("10 instances in level1_Final.dat", text);
    }

    [Fact]
    public void List_with_tag_prints_instances()
    {
        using var dir = Synthetic();
        var text = Run(dir, "list", "1", "--tag", "TXMP");
        Assert.Contains("TXMPwall", text);
        Assert.Contains("placeholder", text);
        Assert.DoesNotContain("AKEV", text);
    }

    [Fact]
    public void Info_prints_parsed_fields()
    {
        using var dir = Synthetic();
        Assert.Contains("Width = 2", Run(dir, "info", "1", "TXMPwall"));
        Assert.Contains("placeholder", Run(dir, "info", "1", "TXMPmissing"));
        Assert.Contains("EnvTest", Run(dir, "info", "1", "#0"));
    }

    [Fact]
    public void Dump_prints_hex_rows_at_instance_offsets()
    {
        using var dir = Synthetic();
        Assert.Contains("0080: 00000000 00000000 01100000 02000200", Run(dir, "dump", "1", "TXMPwall"));
    }

    [Fact]
    public void Export_textures_writes_one_png_per_decoded_texture()
    {
        using var dir = Synthetic();
        var outDir = Path.Combine(dir.Path, "out");
        Assert.Contains("wrote 2 of 3 textures", Run(dir, "export-textures", "1", outDir));
        Assert.Equal(2, Directory.GetFiles(outDir, "*.png").Length);
    }

    [Fact]
    public void Unknown_command_and_unknown_level_are_usage_errors()
    {
        using var dir = Synthetic();
        Assert.Throws<UsageException>(() => Run(dir, "frobnicate", "1"));
        var ex = Assert.Throws<UsageException>(() => Run(dir, "list", "42"));
        Assert.Contains("available", ex.Message);
    }
}
