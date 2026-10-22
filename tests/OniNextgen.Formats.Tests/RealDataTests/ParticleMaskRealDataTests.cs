using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The particle classes' initial action masks (particles.md §1.2, playtest 1), both sets, level0 and every level file.
/// The original copies the mask into every new particle unchanged and consults it only for the Update list [L], so a
/// bit counts only when it falls on an Update action; the rest (most masks are editor junk such as 0xCDCDCDCD) is inert
/// in both engines.
/// </summary>
public class ParticleMaskRealDataTests(ITestOutputHelper output)
{
    private static readonly ParticleActionType[] Switches =
        { ParticleActionType.EnableNow, ParticleActionType.EnableAtTime, ParticleActionType.DisableAtTime };

    /// <summary>Classes whose mask switches off an Update action that nothing in the class switches back on: off for good in the original too.</summary>
    private static readonly Dictionary<string, int[]> PermanentlyOff = new()
    {
        ["env_scan_p04"] = new[] { 4 },          // its AnimatePingPong
        ["testcontrail"] = new[] { 0, 6 },       // test classes, junk mask 0xCDCDCDC1
        ["testcontrail_flat"] = new[] { 0 },
    };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_masked_update_action_is_switched_back_on_by_its_class_except_the_known_ones()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var classes = new Dictionary<string, ParticleClassRecord>(ParticleCatalog.Load(data.Globals));
            foreach (int n in data.LevelNumbers)
            {
                using var files = data.OpenLevel(n);
                foreach (var (k, v) in ParticleCatalog.Load(files.Level)) classes.TryAdd(k, v);
            }
            var masked = classes.Values.Where(c => c.ActionMask != 0).ToList();
            int effective = 0;
            var off = new Dictionary<string, int[]>();
            foreach (var c in masked)
            {
                var update = c.Events.Where(e => e.Event == ParticleEvent.Update).Select(e => (ParticleEventRange?)e).FirstOrDefault();
                if (update is not { } u) continue;
                var bits = Enumerable.Range(u.First, u.End - u.First).Where(i => i < 32 && (c.ActionMask >> i & 1) != 0).ToList();
                if (bits.Count == 0) continue;
                effective++;
                var switched = c.Actions.Where(a => Switches.Contains(a.Type) && a.Inputs.Count > 0 &&
                                                    a.Inputs[0].Kind is ParticleValueKind.Int32 or ParticleValueKind.Float)
                    .Select(a => (int)a.Inputs[0].A).ToHashSet();
                var unswitched = bits.Where(b => !switched.Contains(b)).ToArray();
                if (unswitched.Length > 0) off[c.Name] = unswitched;
            }
            Assert.Equal(102, masked.Count);
            Assert.Equal(25, effective);
            Assert.Equal(PermanentlyOff.OrderBy(p => p.Key).Select(p => (p.Key, string.Join(",", p.Value))),
                off.OrderBy(p => p.Key).Select(p => (p.Key, string.Join(",", p.Value))));
            output.WriteLine($"{set}: {masked.Count} masked classes, {effective} with bits on Update actions, " +
                             $"{off.Count} with an Update action off for good ({string.Join(", ", off.Keys)})");
        }
    }
}
