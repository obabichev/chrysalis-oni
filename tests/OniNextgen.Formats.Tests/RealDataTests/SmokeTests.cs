using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class SmokeTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_loads_strictly_in_both_data_sets()
    {
        var failures = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in data.LevelNumbers)
            {
                try
                {
                    var level = LevelLoader.Load(data, n, new LoadOptions { Strict = true });
                    if (level.Geometry.TriangleCount == 0) failures.Add($"{set} level{n}: no geometry");
                }
                catch (Exception ex)
                {
                    failures.Add($"{set} level{n}: {ex.Message}");
                }
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_supported_instance_in_every_file_parses()
    {
        var failures = new List<string>();
        int parsed = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                using var opened = n == 0 ? null : InstanceFile.Open(data.FilePath(n));
                var file = opened ?? data.Globals;
                foreach (var d in file.Instances.Where(d => !d.IsPlaceholder))
                {
                    var r = new InstanceRef(file, d.Index);
                    try
                    {
                        switch (d.Tag.ToString())
                        {
                            case "PNTA": Pnta.Read(r); break;
                            case "TXCA": Txca.Read(r); break;
                            case "TXMA": Txma.Read(r); break;
                            case "AGQR": Agqr.Read(r); break;
                            case "AGQG": Agqg.Read(r); break;
                            case "AKEV": Akev.Read(r); break;
                            case "ONLV": Onlv.Read(r); break;
                            case "TXMP": TextureLoader.Load(r); break;
                            default: continue;
                        }
                        parsed++;
                    }
                    catch (OniFormatException ex)
                    {
                        failures.Add($"{set}: {ex.Message}");
                    }
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(50))}");
        Assert.True(parsed > 10_000, $"only {parsed} instances parsed");
    }
}
