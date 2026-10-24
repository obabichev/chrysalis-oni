using System.Globalization;
using System.Numerics;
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

    /// <summary>
    /// Every (class, MELE id) pair the level 1–4 placements use (melee id −1 aside), compiled against the class's own
    /// animations (ai.md §4.2 "Compiling a profile"): usable actions / reactions / spacing and the dropped techniques.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_1_to_4_class_compiles_its_profiles()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var kits = new SortedDictionary<string, (MeleeKit Kit, List<string> Warnings)>(StringComparer.Ordinal);
            foreach (int n in new[] { 1, 2, 3, 4 })
            {
                using var level = LevelDataLoader.Load(data, n, armory, new LevelDataOptions(Scripts: false));
                foreach (var p in level.Placements.Where(p => !p.IsPlayer && p.MeleeId != -1))
                {
                    string key = $"{p.ClassName} {p.MeleeId}";
                    if (kits.ContainsKey(key)) continue;
                    var warnings = new List<string>();
                    kits[key] = (MeleeKit.Compile(level.MeleeProfiles[p.MeleeId], level.Classes[p.ClassName].Moves, warnings.Add), warnings);
                }
            }
            string Counts(string key) => kits[key] is var (k, _) ? $"{k.Actions.Count}/{k.Reactions.Count}/{k.Spacing.Count} -{k.Dropped}" : "";

            Assert.Equal(49, kits.Count);
            Assert.All(kits.Values, k => Assert.NotEmpty(k.Kit.Actions));
            Assert.Equal("10/1/5 -0", Counts("thug_wh_1 39"));
            Assert.Equal("3/0/0 -0", Counts("thug_wh_3 18"));
            Assert.Equal("14/5/4 -0", Counts("striker_easy_1 2"));
            Assert.Equal("10/1/5 -0", Counts("thug_mfg_1 3"));
            Assert.Equal("17/2/5 -0", Counts("TCTF_lite_1 1"));
            Assert.Equal("8/1/5 -0", Counts("ninjabot 35"));
            Assert.Equal("22/5/5 -0", Counts("striker_med_1 5"));
            Assert.Equal("26/5/5 -0", Counts("striker_hard_1 6"));
            Assert.Equal("14/6/3 -3", Counts("comguy_1 4"));
            Assert.Equal("melee profile 4 COMGUY: dropped 3 technique(s) the class cannot perform: 'Slide' (SlideForward), 'Slide Left' (SlideLeft), 'Slide Right' (SlideRight)",
                Assert.Single(kits["comguy_1 4"].Warnings));
            Assert.Equal("14/6/5 -1", Counts("mad_bomber 17"));
            Assert.Equal("23/3/0 -1", Counts("barabus 23"));
            Assert.Contains("'Sonic Stomp' (BarabasWave)", kits["barabus 23"].Warnings[0]);
            Assert.Equal("3/1/4 -7", Counts("SH_generic 0"));   // a civilian class with the guard profile: none of its strikes
            Assert.Equal("10/1/4 -0", Counts("bd_1 0"));
            var dropping = kits.Where(k => k.Value.Kit.Dropped > 0).Select(k => k.Key).ToList();
            Assert.Equal(new[] { "SH_generic 0", "barabus 23", "bdfem_3 0", "bdfem_4 0", "comguy_1 4", "comguy_2 4", "comguy_3 4", "mad_bomber 17" }, dropping);
            Assert.All(kits.Values, k => Assert.True(k.Warnings.Count == (k.Kit.Dropped > 0 ? 1 : 0)));
        }
    }

    /// <summary>The level 1 AIs' melee profiles by their placements' ids (ai.md §1.1): −1 is none, with no warnings.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Placements_resolve_their_melee_profile()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
            world.Start();
            foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
            var ais = world.Ai.Ais.ToList();

            Assert.All(ais, a => Assert.Equal(a.Character.Placement!.MeleeId, a.Brain.Ai.Profile.Melee?.Id ?? -1));
            Assert.Equal("-1×5, 0×4, 1×6, 2×14, 4×1, 18×3, 22×1, 35×5, 39×18",
                string.Join(", ", ais.GroupBy(a => a.Brain.Ai.Profile.Melee?.Id ?? -1).OrderBy(g => g.Key).Select(g => $"{g.Key}×{g.Count()}")));
            Assert.Same(level.MeleeProfiles[39], ais.First(a => a.Character.Placement!.MeleeId == 39).Brain.Ai.Profile.Melee);
            // Every id names a profile; since Task 8 each AI's body compiles its profile, warning once per (profile, class)
            // about the techniques its class cannot perform (ruling "Error policy").
            Assert.DoesNotContain(world.Log.Diagnostics, d => d.Message.Contains("melee profile") && d.Message.Contains("does not exist"));
            Assert.Equal(new[] { "Bay4_Comguy_1: 4 COMGUY", "shinatama: 0 Security_Guard" }, world.Log.Diagnostics
                .Where(d => d.Message.Contains("dropped")).Select(d => $"{d.Pos.File}: {d.Message.Split(':')[0]["melee profile ".Length..]}"));
        }
    }

    /// <summary>
    /// MELE 39 compiled against thug_wh_1, an open Konoko 10 units straight ahead, token held, fresh memory (ai.md §4.2
    /// "Choosing a technique"): the combos lead by their base weights; the running punch and the kick stagger need a
    /// run-in (10–25, 6–15) they have no room for.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Thug_wh_1_at_10_units_prefers_its_combos_by_weight()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var kit = MeleeKit.Compile(level.MeleeProfiles[39], level.Classes["thug_wh_1"].Moves);
            var s = new MeleeSituation(10, 0, 0, 0, TargetGuard.Open, false, false, false, true, true, false, 0);
            var weights = kit.Actions.Select(t => MeleeChooser.Weight(t, s, kit.Profile, new MeleeMemory(), null)).ToList();

            Assert.Equal("Punch_Cmbo 160, Kick_Cmbo 120, Running Punch 0, Kick_Stagger 0, Two Fisted Smash 60, Uppercut Punch 20, " +
                         "Low Kick 2, Circle Left 0, Circle Right 0, Taunt 1",
                string.Join(", ", kit.Actions.Zip(weights, (t, w) => FormattableString.Invariant($"{t.Name} {w:0.##}"))));
            var picks = Enumerable.Range(0, 400).Select(seed =>
                MeleeChooser.Pick(kit.Actions, s, kit.Profile, new MeleeMemory(), null, new Random(seed))!.Name).ToList();
            Assert.True(picks.Count(n => n == "Punch_Cmbo") > picks.Count(n => n == "Kick_Cmbo"));
            Assert.DoesNotContain("Running Punch", picks);
        }
    }

    /// <summary>
    /// striker_easy_1 with MELE 2 knocked down 40 times (seeds 0–39) on a flat floor, Konoko standing 12 units from where it
    /// lies — in front of it for even seeds, behind it for odd ones (ai.md §4.2 "Down and up"): it gets up with both of its
    /// profile's get-up kicks, each where its direction fits.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Striker_easy_1_gets_up_with_its_get_up_kicks()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var classes = CombatClassLoader.LoadPlaced(data, 1);
            var striker = FighterSetup.From(classes.First(c => c.Name == "striker_easy_1"));
            var konoko = FighterSetup.From(classes.First(c => c.Name == "konoko_generic"));
            var kit = MeleeKit.Compile(Profiles(data)[2], striker.Moves);
            var seen = new Dictionary<string, int>();
            for (int seed = 0; seed < 40; seed++)
            {
                var world = new CombatWorld(BoxCollisionWorld.Flat());
                var her = world.Spawn(konoko, Vector3.Zero, 0, IdleBrain.Instance, team: 0);
                var melee = new MeleeAi(kit, MeleeSettings.Normal, new Random(seed));
                var ai = world.Spawn(striker, new Vector3(0, 0, 10), MathF.PI, new DelegateBrain((w, self) => melee.Think(w, self, her)), Teams.Syndicate);
                ai.Controller.TryStart(AnimationType.KnockdownHead, force: true);
                for (int i = 0; i < 120 && melee.DazedUntil < 0; i++) world.Step();
                var forward = new Vector3(ai.Forward.X, 0, ai.Forward.Y);
                her.Controller.Teleport(ai.Position + forward * (seed % 2 == 0 ? 12 : -12));
                for (int i = 0; i < 200 && Reactions.StanceOf(ai.Controller) == Stance.Fallen; i++)
                {
                    world.Step();
                    if (melee.Activity.StartsWith("getting up ", StringComparison.Ordinal))
                        seen[melee.Activity] = seen.GetValueOrDefault(melee.Activity) + 1;
                }
            }
            string all = string.Join(", ", seen.Keys.Order());
            Assert.True(seen.ContainsKey("getting up Getup Kick Fwd"), $"{set}: {all}");
            Assert.True(seen.ContainsKey("getting up Getup Kick Back"), $"{set}: {all}");
        }
    }

    /// <summary>
    /// The ruling "Daze and get-up" settled (ai.md §1.2): the original's daze timer reads the class's dazed frames and never
    /// the profile's [L]. striker_easy_1's class says 96–138, its MELE 2 profile 60–100; knocked down, it lies 96–137 ticks.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Where_the_dazed_override_happens()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var striker = FighterSetup.From(CombatClassLoader.LoadPlaced(data, 1).First(c => c.Name == "striker_easy_1"));
            var profile = Profiles(data)[2];
            Assert.Equal((60, 100), (profile.DazedMin, profile.DazedMax));
            Assert.Equal((96, 138), MeleeAi.DazedRange(striker.Stats));

            var lengths = new List<int>();
            for (int seed = 0; seed < 20; seed++)
            {
                var world = new CombatWorld(BoxCollisionWorld.Flat());
                var her = world.Spawn(striker, new Vector3(0, 0, -60), 0, IdleBrain.Instance, team: 0);
                var melee = new MeleeAi(MeleeKit.Compile(profile, striker.Moves), MeleeSettings.Normal, new Random(seed));
                var ai = world.Spawn(striker, Vector3.Zero, MathF.PI, new DelegateBrain((w, self) => melee.Think(w, self, her)), Teams.Syndicate);
                ai.Controller.TryStart(AnimationType.KnockdownHead, force: true);
                for (int i = 0; i < 120 && melee.DazedUntil < 0; i++) world.Step();
                lengths.Add(melee.DazedUntil - world.Tick);
            }
            Assert.All(lengths, n => Assert.InRange(n, 96, 137));
            Assert.True(lengths.Distinct().Count() > 5, $"{set}: {string.Join(", ", lengths)}");
        }
    }

    /// <summary>
    /// The duel check's AI partners (ruling "Duel check", Task 10): the MELE profile most placements of the class use in
    /// the level, else the class's default (ai.md §1).
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Duel_ai_partner_uses_the_level_s_profile_for_its_class()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var found = new List<string>();
            foreach (var (number, className) in new[] { (1, "thug_wh_1"), (1, "striker_easy_1"), (2, "thug_mfg_1"), (3, "comguy_1") })
            {
                using var level = LevelDataLoader.Load(data, number, armory, new LevelDataOptions(Scripts: false));
                var profile = MeleeBrain.ProfileFor(level, className);
                found.Add($"{number}:{className} {profile?.Id} {profile?.Name}");
            }
            Assert.Equal(new[] { "1:thug_wh_1 39 THUG_Wh", "1:striker_easy_1 2 STRIKER_Easy", "2:thug_mfg_1 3 THUG_Air", "3:comguy_1 4 COMGUY" }, found);
        }
    }
}
