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
                            case "M3GM": M3gm.Read(r); break;
                            case "VCRA": Vcra.Read(r); break;
                            case "IDXA": Idxa.Read(r); break;
                            case "TRBS": BodyLoader.Load(n == 0 ? new LevelFiles(file, file) : new LevelFiles(file, data.Globals), r); break;
                            case "TRCM": Trcm.Read(r); break;
                            case "TRGA": Trga.Read(r); break;
                            case "TRTA": Trta.Read(r); break;
                            case "TRIA": Tria.Read(r); break;
                            case "TRMA": Trma.Read(r); break;
                            case "TRAM": Tram.Read(r); break;
                            case "TRAC": Trac.Read(r); break;
                            case "ONCC": Oncc.Read(r); break;
                            case "BINA": Bina.ReadData(r); break;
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

    /// <summary>
    /// Done-when 1: every class copy in every file (124 in AE level0, 566 in the vanilla level files) builds strictly. The
    /// only unresolved names are <see cref="ExpectedMissing"/>, and every class has an idle except vanilla's level 18 sniper.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_character_class_builds_in_both_data_sets()
    {
        var failures = new List<string>();
        var counts = new Dictionary<string, int>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                using var files = data.OpenFiles(n);
                var cache = new CharacterLoadCache();
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder))
                {
                    string where = $"{set} {files.Level.FileName} {d.Name}";
                    try
                    {
                        var c = CharacterLoader.Load(files, new InstanceRef(files.Level, d.Index), new LoadOptions { Strict = true }, cache);
                        counts[set] = counts.GetValueOrDefault(set) + 1;
                        bool sniper = set == "vanilla" && n == 18 && c.ClassName == "sniper_generic";
                        foreach (var name in c.UnresolvedPlaceholders)
                            if (!ExpectedMissing.CollectionAnimations.Contains(name) && !(sniper && name == ExpectedMissing.VanillaSniperCollection))
                                failures.Add($"{where}: unexpected unresolved {name}");
                        if (c.Idle is null != sniper) failures.Add($"{where}: idle {c.Idle?.Name ?? "missing"}");
                        failures.AddRange(c.Issues.Select(i => $"{where}: {i.Message}"));
                        if (c.Textures.Any(t => t is null)) failures.Add($"{where}: missing textures");
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{where}: {ex.Message}");
                    }
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(50))}");
        if (RealData.DataSets().Any(s => s.Set == "ae")) Assert.Equal(124, counts.GetValueOrDefault("ae"));
        if (RealData.DataSets().Any(s => s.Set == "vanilla")) Assert.Equal(566, counts.GetValueOrDefault("vanilla"));
    }

    /// <summary>Done-when 2: every TRAM decodes, and every pose sampled at whole and half frames is finite with unit rotations.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_animation_samples_finite_poses()
    {
        var failures = new List<string>();
        int animations = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                using var files = data.OpenFiles(n);
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Tram.Id && !d.IsPlaceholder))
                {
                    try
                    {
                        var animation = AnimationLoader.Load(new InstanceRef(files.Level, d.Index));
                        for (double f = 0; f <= animation.FrameCount; f += 0.5)
                        {
                            var pose = PoseSampler.SampleFrame(animation, f);
                            bool finite = float.IsFinite(pose.Root.X) && float.IsFinite(pose.Root.Y) && float.IsFinite(pose.Root.Z)
                                          && pose.Rotations.All(q => float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z)
                                                                     && float.IsFinite(q.W) && Math.Abs(q.Length() - 1) < 1e-3f);
                            if (finite) continue;
                            failures.Add($"{set} {files.Level.FileName} {d.Name} frame {f}: not finite or not unit");
                            break;
                        }
                        animations++;
                    }
                    catch (OniFormatException ex)
                    {
                        failures.Add($"{set}: {ex.Message}");
                    }
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(50))}");
        Assert.True(animations > 2_600, $"only {animations} animations sampled");
    }

    /// <summary>
    /// Every level's CHAR placements load with their classes; the only unresolved placements are vanilla level 18's two
    /// striker_easy_1; each level has exactly one player start.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_places_its_characters()
    {
        var failures = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            int total = 0;
            foreach (int n in data.LevelNumbers)
            {
                try
                {
                    var level = LevelCharactersLoader.Load(data, n, new LoadOptions { Strict = true });
                    total += level.Placements.Count;
                    var expectedUnresolved = set == "vanilla" && n == 18 ? 2 : 0;
                    if (level.Unresolved.Count != expectedUnresolved
                        || level.Unresolved.Any(p => p.ClassName != ExpectedMissing.VanillaLevel18Class))
                        failures.Add($"{set} level{n}: unresolved {string.Join(", ", level.Unresolved.Select(p => p.ClassName))}");
                    if (level.Placements.Count(p => p.IsPlayer) != 1) failures.Add($"{set} level{n}: not exactly one player");
                    failures.AddRange(level.Issues.Select(i => $"{set} level{n}: {i.Message}"));
                }
                catch (Exception ex)
                {
                    failures.Add($"{set} level{n}: {ex.Message}");
                }
            }
            if (total != 974) failures.Add($"{set}: {total} placements, expected 974");
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(50))}");
    }

    /// <summary>
    /// Done-when 6 (spec §8.11): Konoko's idle frame 0 mesh spans 17.1 units from sole to crown and her feet touch the
    /// floor point. At OniSpace.Scale 0.1 that is a 1.71 m woman next to 3.3 m doors (the TRAM position track's
    /// precomputed toe-to-head value, 18.31, gives 1.83 m); see docs/formats/environment.md, "Coordinates".
    /// </summary>
    [RealDataFact(RealData.AeVar)]
    public void Konoko_idle_is_about_17_units_tall()
    {
        using var data = GameData.Open(RealData.DataSets().First(s => s.Set == "ae").Folder);
        using var files = data.OpenFiles(0);
        var konoko = CharacterLoader.Load(files, CharacterLoader.Find(files, "konoko_generic")!.Value);
        var world = konoko.IdlePose.World(konoko.Body);
        var heights = konoko.Body.Parts.SelectMany(p => p.Mesh.Positions.Select(v => world[p.Index].Apply(v).Y)).ToList();
        float height = (heights.Max() - heights.Min()) * konoko.BodyScale;
        Assert.InRange(heights.Min(), -0.2f, 0.2f);
        Assert.InRange(height, 16.8f, 17.5f);
        Assert.InRange(height * OniSpace.Scale, 1.68f, 1.75f);
    }
}
