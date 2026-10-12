using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitSampledFrameTests
{
    /// <summary>The animations exported per frame by scripts/make-reference.sh (docs/formats/animations.md).</summary>
    public static readonly string[] Sampled = { "KONOKOidle1", "KONOKOrun_lt", "KONCOMpunch_heavy", "KONCOMthrow_fw_p", "KONCOMdraw_rif" };

    /// <summary>
    /// Our sampler at every integer frame against OniSplit's per-frame Collada: each bone's rotation (rotX·rotY·rotZ in
    /// degrees) within 1e-4 per component (sign-insensitive), and the root x/z/height within 1e-4.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Sampled_frames_match_OniSplit_collada()
    {
        var failures = new List<string>();
        int frames = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (string name in Sampled)
            {
                data.Globals.TryFind("TRAM" + name, out int index);
                var animation = AnimationLoader.Load(new InstanceRef(data.Globals, index));
                var collada = OniSplitCollada.Load(Path.Combine(RealData.Reference!, set, "level0_Final", "animdae", $"TRAM{name}.dae"));
                for (int f = 0; f < animation.FrameCount; f++)
                {
                    var pose = PoseSampler.SampleFrame(animation, f, loop: false);
                    for (int b = 0; b < Bones.Count; b++)
                    {
                        string node = Bones.NodeNames[b];
                        if (collada.Array($"{node}_rotX_ANGLE_output_array") is not { } x) continue;   // overlays export masked bones only
                        var expected = AnimationLoader.FromEuler(x[f], collada.Array($"{node}_rotY_ANGLE_output_array")![f],
                            collada.Array($"{node}_rotZ_ANGLE_output_array")![f]);
                        var ours = pose.Rotations[b];
                        if (Quaternion.Dot(expected, ours) < 0) ours = -ours;
                        float error = MaxComponentDifference(expected, ours);
                        if (error > 1e-4f) failures.Add($"{set} {name} frame {f} {node}: off by {error}");
                    }
                    if (animation.IsOverlay) continue;
                    var root = pose.Root;
                    float rx = collada.Array("pelvis_pos_X_output_array")![f], ry = collada.Array("pelvis_pos_Y_output_array")![f],
                        rz = collada.Array("pelvis_pos_Z_output_array")![f];
                    if (Math.Abs(root.X - rx) > 1e-4f || Math.Abs(root.Y - ry) > 1e-4f || Math.Abs(root.Z - rz) > 1e-4f)
                        failures.Add($"{set} {name} frame {f}: root {root} vs ({rx}, {ry}, {rz})");
                    frames++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
        Assert.True(frames > 400, $"only {frames} frames compared");
    }

    private static float MaxComponentDifference(Quaternion a, Quaternion b) =>
        new[] { a.X - b.X, a.Y - b.Y, a.Z - b.Z, a.W - b.W }.Max(Math.Abs);
}
