using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitGeometryTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Level1_environment_matches_OniSplit_xml()
    {
        var failures = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            var xmlDir = Path.Combine(RealData.Reference!, set, "level1_Final", "xml");
            var expected = OniSplitEnvironmentXml.Read(Directory.GetFiles(xmlDir, "AKEV*.xml").Single());
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(1);
            var env = LevelLoader.ReadEnvironment(files);
            var d = env.Data;

            Check(failures, set, "point count", expected.Points.Count, d.Points.Length);
            for (int i = 0; i < Math.Min(expected.Points.Count, d.Points.Length); i++)
                if (!Close(expected.Points[i], d.Points[i])) failures.Add($"{set} point {i}: {d.Points[i]} vs {expected.Points[i]}");

            Check(failures, set, "texcoord count", expected.TexCoords.Count, d.TexCoords.Length);
            for (int i = 0; i < Math.Min(expected.TexCoords.Count, d.TexCoords.Length); i++)
                if (!Close(expected.TexCoords[i], d.TexCoords[i])) failures.Add($"{set} texcoord {i}: {d.TexCoords[i]} vs {expected.TexCoords[i]}");

            Check(failures, set, "quad count", expected.Quads.Count, d.Quads.Length);
            for (int q = 0; q < Math.Min(expected.Quads.Count, d.Quads.Length); q++)
            {
                var e = expected.Quads[q];
                var a = d.Quads[q];
                string ours = $"{Join(a.P0, a.P1, a.P2, a.P3)} / {Join(a.T0, a.T1, a.T2, a.T3)} / " +
                              $"{string.Join(",", Enumerable.Range(0, 4).Select(c => ColorText(a.Color(c))))} / {FlagText(a.Flags)}";
                string theirs = $"{string.Join(",", e.Points)} / {string.Join(",", e.TexCoords)} / " +
                                $"{string.Join(",", e.Colors)} / {string.Join(" ", e.Flags.OrderBy(x => x, StringComparer.Ordinal))}";
                if (ours != theirs) failures.Add($"{set} quad {q}: ours [{ours}] OniSplit [{theirs}]");
            }

            if (!expected.QuadTextures.SequenceEqual(d.QuadTextures.Select(t => (int)t)))
                failures.Add($"{set}: quad texture indices differ");
            var names = env.TextureLinks.Select(l => files.LinkedDescriptor(env.TextureList, l)?.Name ?? "").ToList();
            if (!expected.TextureNames.SequenceEqual(names))
                failures.Add($"{set}: texture names differ: ours [{string.Join(",", names.Take(5))}...] OniSplit [{string.Join(",", expected.TextureNames.Take(5))}...]");
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
    }

    private static void Check(List<string> failures, string set, string what, int expected, int actual)
    {
        if (expected != actual) failures.Add($"{set} {what}: ours {actual}, OniSplit {expected}");
    }

    private static bool Close(Vector3 a, Vector3 b) => Close(a.X, b.X) && Close(a.Y, b.Y) && Close(a.Z, b.Z);
    private static bool Close(Vector2 a, Vector2 b) => Close(a.X, b.X) && Close(a.Y, b.Y);
    private static bool Close(float a, float b) => Math.Abs(a - b) <= 1e-5f * Math.Max(1f, Math.Abs(a));
    private static string Join(params int[] values) => string.Join(",", values);
    private static string ColorText(uint c) => $"{(c >> 16) & 255} {(c >> 8) & 255} {c & 255} {c >> 24}";

    private static string FlagText(GunkFlags flags) =>
        flags == GunkFlags.None
            ? ""
            : string.Join(" ", flags.ToString().Split(", ").OrderBy(x => x, StringComparer.Ordinal));
}
