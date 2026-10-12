using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitAnimationTests
{
    /// <summary>The files with OniSplit XML exports of every TRAM and TRAC: (set, level number, xml folder).</summary>
    private static IEnumerable<(string Set, GameData Data, InstanceFile File, string Xml)> ExportedFiles(List<IDisposable> open)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            var data = GameData.Open(folder);
            open.Add(data);
            foreach (int n in set == "ae" ? new[] { 0 } : new[] { 0, 1 })
            {
                var file = n == 0 ? data.Globals : InstanceFile.Open(data.FilePath(n));
                if (n != 0) open.Add(file);
                yield return (set, data, file, Path.Combine(RealData.Reference!, set, $"level{n}_Final", "xml"));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Every_TRAM_matches_OniSplit_xml()
    {
        var failures = new List<string>();
        var open = new List<IDisposable>();
        int compared = 0;
        try
        {
            foreach (var (set, _, file, xml) in ExportedFiles(open))
                foreach (var d in file.Instances.Where(d => d.Tag == Tram.Id && !d.IsPlaceholder))
                {
                    var path = OniSplitXml.FileFor(xml, d.Name!);
                    if (!File.Exists(path))
                    {
                        failures.Add($"{set} {file.FileName} {d.Name}: no reference file");
                        continue;
                    }
                    var ours = TramXmlProjection.Project(Tram.Read(new InstanceRef(file, d.Index)), file);
                    var theirs = OniSplitXml.Flatten(OniSplitXml.Root(path), TramXmlProjection.Containers);
                    failures.AddRange(FlatComparison.Differences(ours, theirs, TramXmlProjection.Tolerance, TramXmlProjection.IsFlagList)
                        .Select(f => $"{set} {file.FileName} {d.Name} {f}"));
                    compared++;
                }
        }
        finally
        {
            open.ForEach(o => o.Dispose());
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(40))}");
        Assert.True(compared > 4_500, $"only {compared} TRAMs compared");
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Every_TRAC_matches_OniSplit_xml()
    {
        var failures = new List<string>();
        var open = new List<IDisposable>();
        int compared = 0;
        try
        {
            foreach (var (set, _, file, xml) in ExportedFiles(open))
                foreach (var d in file.Instances.Where(d => d.Tag == Trac.Id && !d.IsPlaceholder))
                {
                    var root = OniSplitXml.Root(OniSplitXml.FileFor(xml, d.Name!));
                    var trac = Trac.Read(new InstanceRef(file, d.Index));
                    string Name(int link) => link == 0 ? "" : file.Instances[(int)((uint)link >> 8)].Name ?? "";
                    var ours = new[] { Name(trac.Parent) }.Concat(trac.Entries.Select(e => $"{e.Weight} {Name(e.Animation)}"));
                    var theirs = new[] { root.Element("ParentCollection")!.Value.Trim() }.Concat(
                        root.Element("Animations")!.Elements().Select(e =>
                            $"{e.Element("Weight")!.Value.Trim()} {e.Element("Animation")!.Value.Trim()}"));
                    if (!ours.SequenceEqual(theirs)) failures.Add($"{set} {file.FileName} {d.Name}: entries differ");
                    compared++;
                }
        }
        finally
        {
            open.ForEach(o => o.Dispose());
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(40))}");
        Assert.True(compared >= 23, $"only {compared} TRACs compared");
    }
}
