using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The combat rules against the real data (docs/formats/combat.md §9, throws-and-inputs.md §9).</summary>
public class CombatRealDataTests
{
    /// <summary>Health of a few classes from the survey (combat.md §7), AE = vanilla.</summary>
    private static readonly Dictionary<string, int> SurveyHealth = new()
    {
        ["konoko_generic"] = 200, ["striker_easy_1"] = 40, ["striker_med_1"] = 55, ["comguy_1"] = 35, ["thug_wh_1"] = 25,
        ["muro_generic"] = 250, ["mutantmuro"] = 325, ["super_ninja_1"] = 400, ["elite_hard_1"] = 120,
    };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_placed_class_loads_with_its_health_and_sane_attack_parts()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var seen = new HashSet<string>();
            foreach (int level in data.LevelNumbers)
            {
                foreach (var c in CombatClassLoader.LoadPlaced(data, level))
                {
                    Assert.True(c.Stats.Health > 0, $"{set} level {level} {c.Name}: health {c.Stats.Health}");
                    if (SurveyHealth.TryGetValue(c.Name, out int health)) Assert.Equal(health, c.Stats.Health);
                    if (!seen.Add(c.Name)) continue;
                    foreach (var a in c.Moves.Animations)
                    foreach (var part in a.Attacks)
                    {
                        string where = $"{set} {c.Name} {a.ShortName} part {part.Start}-{part.End}";
                        Assert.True(part.Start <= part.End && part.Start < a.FrameCount, where);
                        Assert.True(part.Damage > 0, where);
                        Assert.True(MathF.Abs(part.Knockback - 0.4f * part.Damage) < 1e-3f, $"{where}: knockback {part.Knockback}"); // R-Knockback
                    }
                }
            }
            Assert.True(seen.Count > 100, $"{set}: only {seen.Count} classes placed");
        }
    }
}
