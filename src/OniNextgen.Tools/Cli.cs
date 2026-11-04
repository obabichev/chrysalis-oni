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
        usage: onitool [--data <folder>] <command> [args]
          list <level> [--tag TAG]          instance counts per tag, or the instances of one tag
          info <level> <index|name>         parsed fields of one instance (#index or full name)
          dump <level> <index|name>         hex dump of one instance (offsets include the 8-byte header)
          export-textures <level> <outDir>  the level's environment textures as PNG
          export-obj <level> <outDir>       the level's geometry as OBJ + MTL + PNG
          nav-align <level> [--scan]        BNV grid alignment against the level geometry (ai.md §5); --scan
                                            tries cell offsets of -4..4 units
          chars                             character classes with body, texture and animation counts
          anims <class> [--level N]         the class's animations, merged through its collection's parents
          export-char <class> <outDir> [--anim NAME] [--frame N] [--level N]
                                            the posed character as OBJ + MTL + PNG (default: idle, frame 0)
        <level> is a level number; 0 means level0_Final (shared data; list/info/dump only).
        <class> is a class name without the ONCC prefix (e.g. konoko_generic). Classes are taken from the first file
        that has them (level0, then levels in order); --level N uses level N's copy instead (vanilla).
        --data defaults to the ONI_DATA environment variable.
        """;

    public static int Run(string[] args, TextWriter output)
    {
        var rest = args.ToList();
        string? folder = TakeOption(rest, "--data") ?? Environment.GetEnvironmentVariable("ONI_DATA");
        string? tag = TakeOption(rest, "--tag");
        string? anim = TakeOption(rest, "--anim");
        int? frame = ParseOptionalInt(TakeOption(rest, "--frame"), "--frame");
        int? classLevel = ParseOptionalInt(TakeOption(rest, "--level"), "--level");
        bool scan = rest.Remove("--scan");
        if (rest.Count < 1) throw new UsageException("missing command");
        if (string.IsNullOrWhiteSpace(folder)) throw new UsageException("no data folder: pass --data or set ONI_DATA");

        if (rest[0] is "chars" or "anims" or "export-char")
        {
            using var classes = GameData.Open(GameData.ResolveFolder(folder));
            if (classLevel is int l && l != 0 && !classes.LevelNumbers.Contains(l))
                throw new UsageException($"no level {l}; available: 0, {string.Join(", ", classes.LevelNumbers)}");
            switch (rest[0])
            {
                case "chars": Chars(classes, output); break;
                case "anims": Anims(classes, Arg(rest, 1, "<class>"), classLevel, output); break;
                default: ExportChar(classes, Arg(rest, 1, "<class>"), Arg(rest, 2, "<outDir>"), classLevel, anim, frame, output); break;
            }
            return 0;
        }

        if (rest.Count < 2) throw new UsageException("missing level");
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
            case "nav-align": NavAlignment.Run(data, RequireLevel(level), output, scan); break;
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
            case "TXAN": { var txan = Txan.Read(instance); output.WriteLine($"{txan.TicksPerFrame} ticks a frame"); Preview(txan.FrameLinks.Select(l => LinkText(file, l)).ToArray(), output); break; }
            case "AKEV": output.WriteLine(Akev.Read(instance)); break;
            case "ONLV": output.WriteLine(Onlv.Read(instance)); break;
            case "PNTA": Preview(Pnta.Read(instance), output); break;
            case "TXCA": Preview(Txca.Read(instance), output); break;
            case "TXMA": Preview(Txma.Read(instance).Select(l => l == 0 ? "link 0x00000000 -> (none)" : $"link 0x{l:X8} -> #{(uint)l >> 8}").ToArray(), output); break;
            case "AGQR": Preview(Agqr.Read(instance), output); break;
            case "AGQG": Preview(Agqg.Read(instance), output); break;
            case "VCRA": Preview(Vcra.Read(instance), output); break;
            case "IDXA": Preview(Idxa.Read(instance).Select(e => e >= PartMeshBuilder.StripStart ? $"start {e & ~PartMeshBuilder.StripStart}" : $"{e}").ToArray(), output); break;
            case "M3GM": output.WriteLine(M3gm.Read(instance)); break;
            case "TRBS": Preview(Trbs.Read(instance).Select(l => LinkText(file, l)).ToArray(), output); break;
            case "TRCM": output.WriteLine(Trcm.Read(instance)); break;
            case "TRGA": Preview(Trga.Read(instance).Select(l => LinkText(file, l)).ToArray(), output); break;
            case "TRMA": Preview(Trma.Read(instance).Select(l => LinkText(file, l)).ToArray(), output); break;
            case "TRTA": Preview(Trta.Read(instance), output); break;
            case "TRIA": Preview(Tria.Read(instance), output); break;
            case "TRAM": TramInfo(instance, output); break;
            case "TRAC": TracInfo(instance, output); break;
            case "ONCC": OnccInfo(instance, output); break;
            case "BINA": BinaInfo(instance, output); break;
            default: output.WriteLine($"(no parser for {d.Tag} yet; use dump)"); break;
        }
    }

    private static void TramInfo(InstanceRef instance, TextWriter output)
    {
        var r = Tram.Read(instance);
        var h = r.Header;
        var file = instance.File;
        output.WriteLine($"{h.FrameCount} frames at {h.FrameRate} fps, key size {h.KeySize}, type {h.Type} (aiming {h.AimingType}), " +
                         $"{h.FromState} -> {h.ToState}, varient {h.Varient}, flags {h.Flags}");
        output.WriteLine($"used bones {h.UsedBones}, replaced bones {h.ReplacedBones}, final rotation {h.FinalRotation}, " +
                         $"direction {h.Direction}, vocalization {h.Vocalization}, first level {h.FirstLevel}");
        output.WriteLine($"atomic {h.AtomicStart}..{h.AtomicEnd}, invulnerable {h.InvulnerableStart}..{h.InvulnerableEnd}, " +
                         $"pauses hard {h.HardPause} soft {h.SoftPause}, interpolation end {h.EndInterpolation} max {h.MaxInterpolation}, " +
                         $"action frame {h.ActionFrame}, impact '{h.ImpactParticle}'");
        output.WriteLine($"direct animations: {string.Join(", ", h.DirectAnimations.Select(l => LinkText(file, l)))}");
        output.WriteLine($"heights {(r.Heights is null ? "none (RealWorld)" : r.Heights.Length.ToString())}, velocities {r.Velocities.Length}, " +
                         $"keys per bone {string.Join(" ", r.Tracks.Select(t => t.Length))}");
        output.WriteLine($"attacks {r.Attacks.Length}, self-damage {r.SelfDamage.Length}, motion blur {r.MotionBlur.Length}, " +
                         $"shortcuts {r.Shortcuts.Length}, throw {(r.Throw is null ? "no" : "yes")}, footsteps {r.Footsteps.Length}, " +
                         $"particles {r.Particles.Length}, sounds {r.Sounds.Length}, extents {r.Extents.Length}");
        foreach (var a in r.Attacks) output.WriteLine($"  {a}");
        foreach (var s in r.Shortcuts) output.WriteLine($"  {s}");
        if (r.Throw is { } t) output.WriteLine($"  {t}");
    }

    private static void TracInfo(InstanceRef instance, TextWriter output)
    {
        var trac = Trac.Read(instance);
        output.WriteLine($"parent {LinkText(instance.File, trac.Parent)}, {trac.Entries.Length} entries");
        Preview(trac.Entries.Select(e => $"weight {e.Weight,4} {LinkText(instance.File, e.Animation)}").ToArray(), output);
    }

    private static void OnccInfo(InstanceRef instance, TextWriter output)
    {
        var oncc = Oncc.Read(instance);
        var file = instance.File;
        output.WriteLine($"body set {LinkText(file, oncc.BodySet)}, textures {LinkText(file, oncc.BodyTextures)}");
        output.WriteLine($"animations {LinkText(file, oncc.Animations)}, aiming screens {LinkText(file, oncc.AimingScreens)}");
        output.WriteLine($"body size {oncc.MinBodySize}..{oncc.MaxBodySize} (scale {(oncc.MinBodySize + oncc.MaxBodySize) / 2})");
        output.WriteLine($"({oncc.Raw.Length} bytes; other fields are not decoded yet, see docs/formats/characters.md)");
    }

    private static void BinaInfo(InstanceRef instance, TextWriter output)
    {
        var bina = Bina.Read(instance);
        var bytes = Bina.ReadData(instance);
        var tag = Bina.DataTag(bytes);
        output.WriteLine($"{bina.DataSize} bytes at .raw 0x{bina.DataOffset:X}, data tag {tag}");
        if (tag != Objc.Id) return;
        var list = Objc.Parse(bytes, instance.ToString());
        output.WriteLine($"OBJC version {list.Version}, {list.Objects.Count} objects: " +
                         string.Join(", ", list.Objects.GroupBy(o => o.Type.ToString()).Select(g => $"{g.Key} {g.Count()}")));
        var placements = list.Objects.Where(o => o.Type == CharObjects.Id)
            .Select(o => CharacterPlacement.From(CharObjects.Read(o, instance.ToString()))).ToList();
        static string Describe(CharacterPlacement p) =>
            $"#{p.Id} {p.ClassName} '{p.Name}' at {p.Position} facing {p.FacingDegrees} {p.Flags}";
        output.WriteLine("present at start:");
        foreach (var p in placements.Where(p => p.InitiallyPresent)) output.WriteLine($"  {Describe(p)}");
        Preview(placements.Select(Describe).ToArray(), output);
    }

    private static string LinkText(InstanceFile file, int link)
    {
        if (link == 0) return "(none)";
        int index = (int)((uint)link >> 8);
        return index < file.Instances.Count ? $"#{index} {file.Instances[index].Name ?? "(unnamed)"}" : $"#{index} (out of range)";
    }

    private static void Chars(GameData data, TextWriter output)
    {
        var entries = CharacterCatalog.List(data);
        foreach (var group in entries.GroupBy(e => e.Level))
        {
            using var files = data.OpenFiles(group.Key);
            var cache = new CharacterLoadCache();
            foreach (var entry in group)
            {
                var c = CharacterLoader.Load(files, CharacterLoader.Find(files, entry.Name)!.Value, cache: cache);
                output.WriteLine($"{c.ClassName,-28} {c.Source.File.FileName,-18} body {c.Body.Name} ({c.Body.TriangleCount} triangles), " +
                                 $"textures {c.Textures.Count(t => t is not null)}/{c.Textures.Count}, " +
                                 $"animations {c.Animations.Entries.Count}, idle {ShortName(c.Idle?.Name)}, scale {c.BodyScale:0.###}" +
                                 (c.UnresolvedPlaceholders.Count > 0 ? $", unresolved {c.UnresolvedPlaceholders.Count}" : ""));
            }
        }
        output.WriteLine($"{entries.Count} classes");
    }

    private static void Anims(GameData data, string className, int? level, TextWriter output)
    {
        using var files = OpenClass(data, className, level, out var oncc);
        var c = CharacterLoader.Load(files, oncc);
        output.WriteLine($"{c.ClassName} ({c.Source.File.FileName}): {c.Animations.Entries.Count} animations from " +
                         string.Join(" > ", c.Animations.Collections));
        foreach (var e in c.Animations.Entries)
            output.WriteLine($"{(e.Name == c.Idle?.Name ? "*" : " ")} {e.ShortName,-32} {e.Header.FrameCount,4} frames  " +
                             $"{e.Type,-20} {e.FromState} -> {e.ToState}" +
                             (e.Varient == AnimationVarient.None ? "" : $"  [{e.Varient}]") +
                             (e.IsOverlay ? "  overlay" : "") + $"  weight {e.Weight}" + (e.Depth > 0 ? $"  from {e.Collection}" : ""));
        if (c.UnresolvedPlaceholders.Count > 0)
            output.WriteLine($"unresolved: {string.Join(", ", c.UnresolvedPlaceholders)}");
    }

    private static void ExportChar(GameData data, string className, string outDir, int? level, string? anim, int? frame,
        TextWriter output)
    {
        using var files = OpenClass(data, className, level, out var oncc);
        var c = CharacterLoader.Load(files, oncc);
        Animation? animation = c.Idle;
        if (anim is not null)
        {
            var entry = c.Animations.Find(anim)
                        ?? throw new UsageException($"no animation '{anim}' in {c.ClassName}; see 'onitool anims {c.ClassName}'");
            animation = AnimationLoader.Load(entry.Instance);
        }
        int at = frame ?? 0;
        if (animation is not null && (at < 0 || at >= animation.FrameCount))
            throw new UsageException($"frame {at} out of range: {ShortName(animation.Name)} has frames 0..{animation.FrameCount - 1}");
        var pose = animation is null ? Pose.Rest : PoseSampler.SampleFrame(animation, at, loop: false);
        int triangles = CharacterObjWriter.Write(c, pose, outDir);
        output.WriteLine($"wrote {FileNames.Safe(c.ClassName)}.obj ({triangles} triangles, " +
                         (animation is null ? "rest pose: no idle" : $"{ShortName(animation.Name)} frame {at}") + $") to {outDir}");
    }

    private static LevelFiles OpenClass(GameData data, string className, int? level, out InstanceRef oncc)
    {
        int file = level ?? CharacterCatalog.List(data).FirstOrDefault(e => e.Name == className)?.Level
            ?? throw new UsageException($"no character class '{className}'; see 'onitool chars'");
        var files = data.OpenFiles(file);
        if (CharacterLoader.Find(files, className) is { } found)
        {
            oncc = found;
            return files;
        }
        files.Dispose();
        throw new UsageException($"no character class '{className}' in level {file} or level0");
    }

    private static string ShortName(string? name) =>
        name is null ? "(none)" : name.StartsWith("TRAM", StringComparison.Ordinal) ? name[4..] : name;

    private static int? ParseOptionalInt(string? text, string option) =>
        text is null ? null
        : int.TryParse(text, out int value) ? value
        : throw new UsageException($"{option} needs a number, got '{text}'");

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
