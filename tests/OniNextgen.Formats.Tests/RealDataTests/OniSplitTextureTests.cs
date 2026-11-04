using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitTextureTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Animated_textures_match_OniSplit_exports()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var file = InstanceFile.Open(data.FilePath(0));
            var xmlDir = Path.Combine(RealData.Reference!, set, "level0_Final", "xml");
            int animated = 0;
            foreach (var d in file.Instances.Where(d => d.Tag == Txmp.Id && !d.IsPlaceholder && d.Name is not null))
            {
                var xml = Path.Combine(xmlDir, d.Name + ".xml");
                if (!File.Exists(xml) || File.ReadAllText(xml) is not { } text || !text.Contains("<Speed>")) continue;
                var texture = TextureLoader.Load(new InstanceRef(file, d.Index));
                Assert.True(texture.Animation is not null, d.Name);
                Assert.Equal(System.Text.RegularExpressions.Regex.Count(text, "<Image>"), texture.Animation!.FrameCount);
                Assert.Contains($"<Speed>{texture.Animation.TicksPerFrame}<", text);
                Assert.Equal(text.Contains("AnimBackToBack"), (texture.Flags & TextureFlags.AnimPingPong) != 0);
                Assert.Equal(text.Contains("AnimUseLocalTime"), (texture.Flags & TextureFlags.AnimRandomStart) != 0);
                Assert.Equal(text.Contains("AnimIgnoreGlobalTime"), (texture.Flags & TextureFlags.AnimDontAnimate) != 0);
                Assert.All(Enumerable.Range(0, texture.Animation.FrameCount), i => Assert.Equal(texture.Width, texture.Frame(i).Width));
                animated++;
            }
            Assert.True(animated >= 20, $"{set}: {animated}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Decoded_textures_match_OniSplit_exports()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                var path = data.FilePath(n);
                using var file = InstanceFile.Open(path);
                var tgaDir = Path.Combine(RealData.Reference!, set, Path.GetFileNameWithoutExtension(path), "tga");
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var d in file.Instances.Where(d => d.Tag == Txmp.Id && !d.IsPlaceholder && d.Name is not null))
                {
                    var tga = Path.Combine(tgaDir, OniSplitFileName(d.Name!, firstOfItsName: seen.Add(d.Name!)) + ".tga");
                    if (!File.Exists(tga))
                    {
                        failures.Add($"{set} {file.FileName} {d.Name}: no reference file {tga}");
                        continue;
                    }

                    var instance = new InstanceRef(file, d.Index);
                    var ours = TextureLoader.Load(instance);
                    var format = Txmp.Read(instance).Format;
                    var (width, height, theirs) = TgaReader.Read(tga);
                    if (width != ours.Width || height != ours.Height)
                    {
                        failures.Add($"{set} {file.FileName} {d.Name}: {ours.Width}x{ours.Height} vs OniSplit {width}x{height}");
                        continue;
                    }

                    int at = FirstMismatch(format, ours.Rgba, theirs);
                    if (at >= 0)
                        failures.Add($"{set} {file.FileName} {d.Name} ({format}) pixel {at / 4 % width},{at / 4 / width}: " +
                                     $"ours {Pixel(ours.Rgba, at)} OniSplit {Pixel(theirs, at)}");
                    compared++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(50))}");
        Assert.True(compared > 2_000, $"only {compared} textures compared");
    }

    /// <summary>
    /// OniSplit writes one file per name. It percent-encodes '/' (as %2F), and when a later texture of the same file
    /// has a name that differs from an earlier one only by case (so it would overwrite it on case-insensitive file
    /// systems) it percent-encodes the first character after the four-letter tag prefix (Left, then left, becomes %6Ceft).
    /// </summary>
    private static string OniSplitFileName(string name, bool firstOfItsName)
    {
        var text = new StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            text.Append(c == '/' || (i == 4 && !firstOfItsName) ? $"%{(int)c:X2}" : c.ToString());
        }
        return text.ToString();
    }

    /// <summary>Compares at source precision (see docs/formats/textures.md). Returns the byte index of the first bad pixel or -1.</summary>
    private static int FirstMismatch(TexturePixelFormat format, byte[] ours, byte[] theirs)
    {
        for (int i = 0; i < ours.Length; i += 4)
        for (int c = 0; c < 4; c++)
        {
            int o = ours[i + c], t = theirs[i + c];
            bool same = format switch
            {
                TexturePixelFormat.Bgr555 or TexturePixelFormat.Bgra5551 => c == 3 ? o == t : o >> 3 == t >> 3,
                TexturePixelFormat.Bgra4444 => o >> 4 == t >> 4,
                TexturePixelFormat.Dxt1 => c == 3 ? o == t : Math.Abs(o - t) <= 8,
                _ => o == t,
            };
            if (!same) return i;
        }
        return -1;
    }

    private static string Pixel(byte[] rgba, int at) => $"({rgba[at]},{rgba[at + 1]},{rgba[at + 2]},{rgba[at + 3]})";
}
