using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Weapons, power-ups and armed characters placed in the levels (docs/formats/weapons.md §5.2).</summary>
public class WeaponPlacementRealDataTests
{
    /// <summary>Per level: WEAP classes (sorted), PWRU counts AMMB/AMME/HYPO/SHLD/INVI/ALSI, armed CHAR / all CHAR.</summary>
    private static readonly Dictionary<int, (string Weapons, string PowerUps, int Armed, int All)> Survey = new()
    {
        [1] = ("", "4/2/1/0/0/1", 12, 58),
        [2] = ("", "1/1/0/0/0/0", 15, 39),
        [3] = ("w3_phr", "2/4/5/0/1/0", 23, 65),
        [4] = ("", "2/3/2/1/0/0", 20, 50),
        [6] = ("", "1/5/0/3/2/1", 47, 96),
        [8] = ("w3_phr w8_mbo w8_mbo", "2/0/0/1/5/0", 44, 138),
        [9] = ("w5_sbg w8_mbo w8_mbo", "2/1/4/1/3/0", 27, 76),
        [10] = ("w5_sbg", "1/1/5/1/0/0", 17, 63),
        [11] = ("w5_sbg", "1/1/3/0/0/0", 23, 55),
        [12] = ("w5_sbg", "1/2/11/3/3/0", 21, 54),
        [13] = ("", "0/1/2/0/1/0", 4, 31),
        [14] = ("", "1/0/1/0/2/0", 33, 68),
        [18] = ("w2_sap w6_vdg w9_scr w9_scr", "3/1/6/3/1/0", 28, 91),
        [19] = ("w4_psm w5_sbg", "5/5/9/1/7/0", 34, 90),
    };

    private static IEnumerable<(string Set, GameData Data, int Level, InstanceFile File)> Levels()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in data.LevelNumbers)
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                yield return (set, data, n, file);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Counts_per_level_match_the_survey()
    {
        var totals = new Dictionary<string, (int Weapons, int PowerUps, int Armed)>();
        foreach (var (set, _, n, file) in Levels())
        {
            var weapons = PlacementLoader.ReadWeapons(file);
            var powerUps = PlacementLoader.ReadPowerUps(file);
            var characters = PlacementLoader.Read(file);
            var counts = string.Join("/", Enum.GetValues<PowerUpKind>().Select(k => powerUps.Count(p => p.Kind == k)));
            var actual = (string.Join(" ", weapons.Select(w => w.WeaponClass).OrderBy(w => w, StringComparer.Ordinal)), counts,
                characters.Count(c => c.HasWeapon), characters.Count);
            Assert.True(Survey.TryGetValue(n, out var expected), $"{set} level {n} is not in the survey");
            Assert.Equal(expected, actual);
            var t = totals.GetValueOrDefault(set);
            totals[set] = (t.Weapons + weapons.Count, t.PowerUps + powerUps.Count, t.Armed + actual.Item3);
        }
        Assert.Equal(new[] { (16, 143, 348), (16, 143, 348) }, totals.Values);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_placed_or_carried_weapon_name_resolves()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var catalog = WeaponCatalog.Load(data);
            var names = new SortedSet<string>(StringComparer.Ordinal);
            foreach (int n in data.LevelNumbers)
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                names.UnionWith(PlacementLoader.ReadWeapons(file).Select(w => w.WeaponClass));
                names.UnionWith(PlacementLoader.Read(file).Where(c => c.HasWeapon).Select(c => c.Weapon));
            }
            Assert.All(names, name => Assert.True(catalog.ContainsKey(name), $"{set}: {name} does not resolve"));
            Assert.Equal(new[] { "w11_ba1", "w1_tap", "w2_sap", "w3_phr", "w4_psm", "w5_sbg", "w6_vdg", "w7_scc", "w8_mbo", "w9_scr" }, names);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Player_starts_armed_only_in_levels_2_3_4_18()
    {
        var armed = new List<string>();
        foreach (var (set, _, n, file) in Levels())
        {
            var player = PlacementLoader.Read(file).Where(c => c.IsPlayer).ToList();
            foreach (var p in player.Where(p => p.HasWeapon))
                armed.Add($"{set} {n} {p.Weapon} {p.AmmoPercentage}% clips {p.SpareClips} cells {p.SpareCells}");
        }
        Assert.Equal(new[]
        {
            "ae 2 w1_tap 100% clips 1 cells 0", "ae 3 w1_tap 100% clips 1 cells 0", "ae 4 w1_tap 100% clips 1 cells 0",
            "ae 18 w1_tap 100% clips 0 cells 0",
            "vanilla 2 w1_tap 100% clips 1 cells 0", "vanilla 3 w1_tap 100% clips 1 cells 0", "vanilla 4 w1_tap 100% clips 1 cells 0",
            "vanilla 18 w1_tap 100% clips 0 cells 0",
        }, armed);
    }
}
