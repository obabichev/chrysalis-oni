using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitBodyTests
{
    /// <summary>
    /// Konoko's highest-detail body against OniSplit's Collada: AE level0 konoko_body_high.dae, and vanilla level1's
    /// TRBSkonoko_body_high_TRCM&lt;index&gt;.dae (named after the TRCM in slot 4, so the file name also checks the slot).
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Konoko_body_matches_OniSplit_dae()
    {
        var failures = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenFiles(set == "ae" ? 0 : 1);
            files.Level.TryFind("TRBSkonoko_body_high", out int index);
            var trbs = new InstanceRef(files.Level, index);
            var body = BodyLoader.Load(files, trbs);
            int trcm = (int)((uint)Trbs.Read(trbs)[BodyLoader.DetailSlot] >> 8);
            string dae = set == "ae"
                ? Path.Combine(RealData.Reference!, "ae", "level0_Final", "dae", "konoko_body_high.dae")
                : Path.Combine(RealData.Reference!, "vanilla", "level1_Final", "xml", $"TRBSkonoko_body_high_TRCM{trcm}.dae");
            var collada = OniSplitCollada.Load(dae);
            var nodes = collada.Nodes();

            foreach (var part in body.Parts)
            {
                var (translate, parent) = nodes[part.Name];
                if (Vector3.Distance(translate, part.Offset) > 2e-6f)
                    failures.Add($"{set} {part.Name}: offset {part.Offset} vs {translate}");
                string? ourParent = part.Parent < 0 ? null : body.Parts[part.Parent].Name;
                if (parent != ourParent) failures.Add($"{set} {part.Name}: parent {ourParent} vs {parent}");

                var corners = collada.Corners(part.Name);
                var mesh = part.Mesh;
                if (corners.Count != mesh.Triangles.Length)
                {
                    failures.Add($"{set} {part.Name}: {mesh.TriangleCount} triangles vs {corners.Count / 3}");
                    continue;
                }
                for (int t = 0; t < mesh.TriangleCount; t++)
                {
                    // Same triangle and winding; OniSplit may start a flipped triangle at another corner.
                    bool same = Enumerable.Range(0, 3).Any(r => Enumerable.Range(0, 3).All(k =>
                        Matches(mesh, mesh.Triangles[3 * t + (k + r) % 3], corners[3 * t + k])));
                    if (!same)
                    {
                        failures.Add($"{set} {part.Name} triangle {t}: ours " +
                                     string.Join(" ", Enumerable.Range(0, 3).Select(k => mesh.Positions[mesh.Triangles[3 * t + k]])) +
                                     ", OniSplit " + string.Join(" ", Enumerable.Range(0, 3).Select(k => corners[3 * t + k].Position)));
                        break;
                    }
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
    }

    /// <summary>Position and normal within 1e-4 (spec §5), texcoord (u, 1 − v) within 0.005 (docs/formats/bodies.md).</summary>
    private static bool Matches(PartMesh mesh, int v, (Vector3 Position, Vector3 Normal, Vector2 TexCoord) corner) =>
        Vector3.Distance(corner.Position, mesh.Positions[v]) <= 1e-4f
        && Vector3.Distance(corner.Normal, mesh.Normals[v]) <= 1e-4f
        && Vector2.Distance(corner.TexCoord, new Vector2(mesh.Uvs[v].X, 1 - mesh.Uvs[v].Y)) <= 0.005f;
}
