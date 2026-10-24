using System.Globalization;
using System.Xml.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The MELE melee profiles of level0 against the survey (ai.md §4.2, §8) and the OniSplit export, both data sets.</summary>
public class MeleeRealDataTests
{
    private static IReadOnlyDictionary<int, MeleeProfile> Profiles(GameData data) => MeleeProfiles.Read(data.Globals);

    private static string Moves(MeleeTechnique t) => string.Join(", ", t.Moves.Select(m => m.Kind switch
    {
        MeleeMoveKind.Position when m.Name.StartsWith("Close", StringComparison.Ordinal) || m.Name.StartsWith("Run", StringComparison.Ordinal)
            => FormattableString.Invariant($"{m.Kind} {m.Name} ({m.P0}, {m.P1}, {m.P2})"),
        MeleeMoveKind.Maneuver when m.Name == "Pause" => FormattableString.Invariant($"{m.Kind} {m.Name} {m.P0}"),
        _ => $"{m.Kind} {m.Name}",
    }));

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Mele_has_45_profiles()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);

            Assert.Equal(Enumerable.Range(0, 42).Concat(new[] { 55, 56, 57 }), Profiles(data).Keys.Order());
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Mele_39_THUG_Wh()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[39];

            Assert.Equal(("THUG_Wh", "thug_wh_1"), (p.Name, p.ClassName));
            Assert.Equal((100, 10, 25, 30, 25, 10), (p.Notice, p.DodgeBase, p.DodgeExtra, p.DodgeDamageThreshold, p.BlockSingle, p.BlockGroup));
            Assert.Equal(new MeleeWeights(2, 0.5f, 1.5f, 1.2f, 0.7f, 0.5f, 2), p.Weights);
            Assert.Equal((60, 100), (p.DazedMin, p.DazedMax));
            Assert.Equal((10, 1, 5), (p.Actions.Count, p.Reactions.Count, p.Spacing.Count));
            var combo = p.Actions[0];
            Assert.Equal(("Punch_Cmbo", 80, 0, MeleeTechniqueFlags.Interruptible), (combo.Name, combo.Weight, combo.RepeatDelay, combo.Flags));
            Assert.Equal("Position CloseForward (0, 15, 5), Attack P, Attack PP, Attack PPP, Maneuver Pause 0.7", Moves(combo));
            Assert.Equal(new[] { "Punch_Cmbo", "Kick_Cmbo", "Running Punch", "Kick_Stagger", "Two Fisted Smash", "Uppercut Punch",
                "Low Kick", "Circle Left", "Circle Right", "Taunt" }, p.Actions.Select(t => t.Name));
            Assert.Equal(new[] { 80, 60, 60, 30, 30, 10, 1, 1, 1, 1 }, p.Actions.Select(t => t.Weight));
            Assert.Equal("Evade RollForward", Moves(p.Reactions[0]));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Mele_2_STRIKER_Easy()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[2];

            Assert.Equal(("STRIKER_Easy", "striker_easy_1"), (p.Name, p.ClassName));
            Assert.Equal((80, 30, 30, 30, 50, 10), (p.Notice, p.DodgeBase, p.DodgeExtra, p.DodgeDamageThreshold, p.BlockSingle, p.BlockGroup));
            Assert.Equal((14, 5, 4), (p.Actions.Count, p.Reactions.Count, p.Spacing.Count));
            var throwing = p.Actions.Single(t => t.Name == "Low_Kick/Throw");
            Assert.Equal("Position CloseForward (0, 12, 5), Attack KD, Throw P_Front", Moves(throwing));
            var running = p.Actions.Single(t => t.Name == "Running_Punch");
            Assert.Equal((MeleeTechniqueFlags.GenerousDirection, 40, 180), (running.Flags, running.Weight, running.RepeatDelay));
            Assert.Equal("Position RunForward (14, 20, 3), Attack R_P, Maneuver Pause 0.65", Moves(running));
            Assert.Equal(new[] { "Attack GETUP_KF", "Attack GETUP_KB" },
                p.Actions.Where(t => t.Name.StartsWith("Getup", StringComparison.Ordinal)).Select(Moves));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Mele_9_NINJA_Easy_Spinning_Suplex()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[9];
            var suplex = p.Actions[0];

            Assert.Equal(("NINJA_Easy", "ninja_easy_1"), (p.Name, p.ClassName));
            Assert.Equal(("Spinning Suplex", 80, 10, 600), (suplex.Name, suplex.Weight, suplex.Importance, suplex.RepeatDelay));
            Assert.Equal("Position CloseForward (0, 10, 4.5), Throw P_Behind", Moves(suplex));
        }
    }

    /// <summary>
    /// Every profile against OniSplit's <c>BINACJBOMelee Profile.xml</c> (AE level0; vanilla level0 is byte-identical
    /// [D]): every scalar, and every technique's name, flags, weight, importance, repeat delay and moves with the
    /// parameters the export shows (Attacks, Evades, Maneuvers = our actions, reactions, spacing).
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Every_profile_matches_the_onisplit_export()
    {
        var xml = XDocument.Load(Path.Combine(RealData.Reference!, "ae", "level0_Final", "xml", "BINACJBOMelee Profile.xml"))
            .Descendants("MELE").Select(c => c.Element("OSD")!).ToList();
        Assert.Equal(45, xml.Count);
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var ours = Profiles(data);
            int techniques = 0, moves = 0;
            foreach (var x in xml)
            {
                string V(string path) => path.Split('/').Aggregate(x, (e, name) => e.Element(name)!).Value.Trim();
                float F(string path) => float.Parse(V(path), CultureInfo.InvariantCulture);
                int I(string path) => int.Parse(V(path), CultureInfo.InvariantCulture);
                var p = ours[I("MeleeId")];
                Assert.Equal((V("Name"), V("CharacterClass")), (p.Name, p.ClassName));
                Assert.Equal((I("Notice"), I("Dodge/Base"), I("Dodge/Extra"), I("Dodge/ExtraDamageThreshold"), I("BlockSkill/Single"), I("BlockSkill/Group")),
                    (p.Notice, p.DodgeBase, p.DodgeExtra, p.DodgeDamageThreshold, p.BlockSingle, p.BlockGroup));
                Assert.Equal(new MeleeWeights(F("NotBlocked"), F("MustChangeStance"), F("BlockedButUnblockable"), F("BlockedButHasStagger"),
                    F("BlockedButHasBlockstun"), F("Blocked"), F("ThrowDanger")), p.Weights);
                Assert.Equal((I("DazedMinFrames"), I("DazedMaxFrames")), (p.DazedMin, p.DazedMax));
                foreach (var (list, section) in new[] { (p.Actions, "Attacks"), (p.Reactions, "Evades"), (p.Spacing, "Maneuvers") })
                {
                    var xt = x.Element(section)?.Elements("Technique").ToList() ?? new List<XElement>();
                    Assert.Equal(xt.Count, list.Count);
                    for (int i = 0; i < xt.Count; i++)
                    {
                        var (t, e) = (list[i], xt[i]);
                        string flags = string.Join(" ", ((MeleeTechniqueFlags[])[MeleeTechniqueFlags.Interruptible, MeleeTechniqueFlags.GenerousDirection,
                            MeleeTechniqueFlags.Fearless]).Where(t.Has).Select(f => f == MeleeTechniqueFlags.GenerousDirection ? "GenerousDir" : f.ToString()));
                        Assert.Equal((e.Element("Name")!.Value, e.Element("Flags")!.Value.Trim(), int.Parse(e.Element("Weight")!.Value),
                            int.Parse(e.Element("Importance")!.Value), int.Parse(e.Element("RepeatDelay")!.Value)),
                            (t.Name, flags, t.Weight, t.Importance, t.RepeatDelay));
                        var xm = e.Element("Moves")!.Elements().ToList();
                        Assert.Equal(xm.Count, t.Moves.Count);
                        for (int j = 0; j < xm.Count; j++)
                        {
                            var m = t.Moves[j];
                            Assert.Equal((xm[j].Name.LocalName, xm[j].Attribute("Type")!.Value), (m.Kind.ToString(), m.Name));
                            var parameters = xm[j].Attributes().Where(a => a.Name != "Type")
                                .Select(a => float.Parse(a.Value, CultureInfo.InvariantCulture)).ToArray();
                            Assert.Equal(parameters, new[] { m.P0, m.P1, m.P2 }.Take(parameters.Length));
                            moves++;
                        }
                        techniques++;
                    }
                }
            }
            Assert.Equal((1199, 2667), (techniques, moves));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Ae_and_vanilla_profiles_are_identical()
    {
        var sets = RealData.DataSets().Select(s =>
        {
            using var data = GameData.Open(s.Folder);
            return Profiles(data);
        }).ToList();
        Assert.Equal(2, sets.Count);
        string Text(MeleeProfile p) => string.Join(" | ", new[] { $"{p with { Actions = [], Reactions = [], Spacing = [] }}" }
            .Concat(p.Actions.Concat(p.Reactions).Concat(p.Spacing).Select(t => $"{t with { Moves = [] }} {string.Join(",", t.Moves)}")));

        Assert.Equal(sets[0].Keys.Order(), sets[1].Keys.Order());
        Assert.All(sets[0].Keys, id => Assert.Equal(Text(sets[0][id]), Text(sets[1][id])));
    }

    /// <summary>Every MELE id of the level 1–4 placements other than −1 names a profile (ai.md §1.1); the loader keeps all 45.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_to_4_melee_ids_name_profiles()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var profiles = Profiles(data);
            var ids = new SortedSet<int>();
            foreach (int n in new[] { 1, 2, 3, 4 })
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                ids.UnionWith(PlacementLoader.Read(file).Where(p => !p.IsPlayer).Select(p => p.MeleeId));
            }

            Assert.Equal(new[] { -1, 0, 1, 2, 3, 4, 5, 6, 17, 18, 22, 23, 35, 36, 39 }, ids);
            Assert.All(ids.Where(id => id != -1), id => Assert.True(profiles.ContainsKey(id), $"MELE {id}"));

            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var warnings = new List<string>();
            Assert.Equal(45, level.MeleeProfiles.Count);
            Assert.All(level.Placements, p => level.MeleeProfile(p.MeleeId, warnings.Add));
            Assert.Empty(warnings);
            Assert.Equal("THUG_Wh", level.MeleeProfile(39, warnings.Add)!.Name);
        }
    }
}
