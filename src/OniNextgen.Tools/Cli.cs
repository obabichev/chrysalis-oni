using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Export;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Tools;

public sealed class UsageException(string message) : Exception(message);

public static class Cli
{
    public const string Usage = """
        usage: onitool [--data <folder>] <command> <level> [args]
          list <level> [--tag TAG]          instance counts per tag, or the instances of one tag
          info <level> <index|name>         parsed fields of one instance (#index or full name)
          dump <level> <index|name>         hex dump of one instance (offsets include the 8-byte header)
          export-textures <level> <outDir>  the level's environment textures as PNG
          export-obj <level> <outDir>       the level's geometry as OBJ + MTL + PNG
        <level> is a level number; 0 means level0_Final (shared data; list/info/dump only).
        --data defaults to the ONI_DATA environment variable.
        """;

    public static int Run(string[] args, TextWriter output)
    {
        var rest = args.ToList();
        string? folder = TakeOption(rest, "--data") ?? Environment.GetEnvironmentVariable("ONI_DATA");
        string? tag = TakeOption(rest, "--tag");
        if (rest.Count < 2) throw new UsageException("missing command or level");
        if (string.IsNullOrWhiteSpace(folder)) throw new UsageException("no data folder: pass --data or set ONI_DATA");
        if (!int.TryParse(rest[1], out int level)) throw new UsageException($"invalid level '{rest[1]}'");

        using var data = GameData.Open(GameData.ResolveFolder(folder));
        if (level != 0 && !data.LevelNumbers.Contains(level))
            throw new UsageException($"no level {level}; available: 0, {string.Join(", ", data.LevelNumbers)}");

        switch (rest[0])
        {
            case "list": WithFile(data, level, file => List(file, tag, output)); break;
            case "info": WithFile(data, level, file => Info(file, Arg(rest, 2, "<index|name>"), output)); break;
            case "dump": WithFile(data, level, file => Dump(file, Arg(rest, 2, "<index|name>"), output)); break;
            case "export-textures": ExportTextures(data, RequireLevel(level), Arg(rest, 2, "<outDir>"), output); break;
            case "export-obj": ExportObj(data, RequireLevel(level), Arg(rest, 2, "<outDir>"), output); break;
            default: throw new UsageException($"unknown command '{rest[0]}'");
        }
        return 0;
    }

    private static void List(InstanceFile file, string? tag, TextWriter output)
    {
        if (tag is null)
        {
            foreach (var group in file.Instances.GroupBy(d => d.Tag).OrderBy(g => g.Key.ToString(), StringComparer.Ordinal))
            {
                int placeholders = group.Count(d => d.IsPlaceholder);
                output.WriteLine($"{group.Key} {group.Count() - placeholders,7}"
                                 + (placeholders > 0 ? $" (+{placeholders} placeholders)" : ""));
            }
            output.WriteLine($"{file.Instances.Count} instances in {file.FileName}");
            return;
        }

        var wanted = Tag.Parse(tag);
        foreach (var d in file.Instances.Where(d => d.Tag == wanted))
            output.WriteLine($"#{d.Index,-6} {d.Tag} {d.Size,9} {(d.IsPlaceholder ? "placeholder" : ""),-11} {d.Name}");
    }

    private static void Info(InstanceFile file, string which, TextWriter output)
    {
        var instance = Find(file, which);
        var d = instance.Descriptor;
        output.WriteLine($"{file.FileName} #{d.Index} {d.Tag} {d.Name ?? "(unnamed)"} size {d.Size} flags 0x{(uint)d.Flags:X}");
        if (d.IsPlaceholder)
        {
            output.WriteLine("placeholder: resolved by name (level, then level0) at load time");
            return;
        }

        switch (d.Tag.ToString())
        {
            case "TXMP": output.WriteLine(Txmp.Read(instance)); break;
            case "AKEV": output.WriteLine(Akev.Read(instance)); break;
            case "ONLV": output.WriteLine(Onlv.Read(instance)); break;
            case "PNTA": Preview(Pnta.Read(instance), output); break;
            case "TXCA": Preview(Txca.Read(instance), output); break;
            case "TXMA": Preview(Txma.Read(instance).Select(l => l == 0 ? "link 0x00000000 -> (none)" : $"link 0x{l:X8} -> #{(uint)l >> 8}").ToArray(), output); break;
            case "AGQR": Preview(Agqr.Read(instance), output); break;
            case "AGQG": Preview(Agqg.Read(instance), output); break;
            default: output.WriteLine($"(no parser for {d.Tag} yet; use dump)"); break;
        }
    }

    private static void Dump(InstanceFile file, string which, TextWriter output)
    {
        var instance = Find(file, which);
        var data = instance.Data;
        output.WriteLine($"{instance} ({data.Length} bytes)");
        for (int offset = 0; offset < data.Length; offset += 16)
        {
            var line = new StringBuilder($"{offset:X4}:");
            for (int i = offset; i < Math.Min(offset + 16, data.Length); i++)
            {
                if ((i - offset) % 4 == 0) line.Append(' ');
                line.Append(data[i].ToString("x2"));
            }
            output.WriteLine(line);
        }
    }

    private static void ExportTextures(GameData data, int level, string outDir, TextWriter output)
    {
        var loaded = LevelLoader.Load(data, level);
        Directory.CreateDirectory(outDir);
        int written = 0;
        for (int i = 0; i < loaded.Textures.Count; i++)
        {
            if (loaded.Textures[i] is not { } texture) continue;
            using var stream = File.Create(Path.Combine(outDir, $"{i:D3}_{FileNames.Safe(texture.Name ?? "unnamed")}.png"));
            PngWriter.Write(stream, texture.Width, texture.Height, texture.Rgba);
            written++;
        }
        output.WriteLine($"wrote {written} of {loaded.Textures.Count} textures to {outDir}");
        ReportIssues(loaded, output);
    }

    private static void ExportObj(GameData data, int level, string outDir, TextWriter output)
    {
        var loaded = LevelLoader.Load(data, level);
        ObjWriter.Write(loaded, outDir);
        output.WriteLine($"wrote level{level}.obj ({loaded.Geometry.TriangleCount} triangles) to {outDir}");
        ReportIssues(loaded, output);
    }

    private static void ReportIssues(Level level, TextWriter output)
    {
        foreach (var issue in level.Issues) output.WriteLine($"issue: {issue.Message}");
        if (level.UnresolvedPlaceholders.Count > 0)
            output.WriteLine($"unresolved placeholders: {string.Join(", ", level.UnresolvedPlaceholders)}");
    }

    private static void Preview<T>(T[] items, TextWriter output)
    {
        output.WriteLine($"{items.Length} elements");
        foreach (var item in items.Take(8)) output.WriteLine($"  {item}");
        if (items.Length > 8) output.WriteLine("  ...");
    }

    private static InstanceRef Find(InstanceFile file, string which)
    {
        if (int.TryParse(which.TrimStart('#'), out int index))
            return index >= 0 && index < file.Instances.Count
                ? new InstanceRef(file, index)
                : throw new UsageException($"no instance #{index} in {file.FileName}");
        var match = file.Instances.FirstOrDefault(d => d.Name == which)
                    ?? throw new UsageException($"no instance named '{which}' in {file.FileName}");
        return new InstanceRef(file, match.Index);
    }

    private static void WithFile(GameData data, int level, Action<InstanceFile> action)
    {
        if (level == 0)
        {
            action(data.Globals);
            return;
        }
        using var files = data.OpenLevel(level);
        action(files.Level);
    }

    private static int RequireLevel(int level) =>
        level > 0 ? level : throw new UsageException("exports need a level number above 0");

    private static string Arg(List<string> args, int index, string name) =>
        index < args.Count ? args[index] : throw new UsageException($"missing {name}");

    private static string? TakeOption(List<string> args, string name)
    {
        int i = args.IndexOf(name);
        if (i < 0) return null;
        if (i + 1 >= args.Count) throw new UsageException($"{name} needs a value");
        var value = args[i + 1];
        args.RemoveRange(i, 2);
        return value;
    }
}
