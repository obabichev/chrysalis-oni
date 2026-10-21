using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Every name the waits, <c>chr_animate</c> and <c>chr_envanim</c> of levels 1–2 use resolves (R-WaitAnim, R-Animate).</summary>
public class ScriptedAnimationRealDataTests(ITestOutputHelper output)
{
    private static string Text(Expr e) => e switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" };

    /// <summary>The calls of <paramref name="names"/> in the level's scripts, as their argument texts.</summary>
    private static List<(string Command, List<string> Args)> Calls(LevelData level, params string[] names) =>
        level.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => TriggerVolumeRealDataTests.Calls(f.Body))
            .Where(c => names.Contains(c.Name)).Select(c => (c.Name, c.Args.Select(Text).ToList())).ToList();

    /// <summary>The class of the character a script names: the player (0, her name), a placement by name, or an AISA id.</summary>
    private static string? ClassOf(LevelData level, string who)
    {
        var player = level.Placements.First(p => p.IsPlayer);
        if (who == "0" || who == player.Name) return player.ClassName;
        if (int.TryParse(who, out int id))
            return level.Characters.LegacySetups.TryGetValue(id, out var setup) ? setup.ClassName : null;
        return level.Placements.FirstOrDefault(p => p.Name == who)?.ClassName;
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_wait_name_of_levels_1_and_2_resolves()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var types = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var states = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                foreach (var (_, args) in Calls(level, "chr_wait_animtype")) types.UnionWith(args.Skip(1));
                foreach (var (_, args) in Calls(level, "chr_wait_animstate")) states.UnionWith(args.Skip(1));
                foreach (var (_, args) in Calls(level, "chr_wait_animation"))
                {
                    // Each call names at least one TRAM of the character's class (level 1 also names a crouch roll the
                    // player's class lacks: that name can never match, as in the original).
                    var moves = level.Setups[ClassOf(level, args[0])!].Moves;
                    var lacking = args.Skip(1).Where(n => moves.Find(n) is null).ToList();
                    Assert.True(lacking.Count < args.Count - 1, string.Join(" ", args));
                    if (lacking.Count > 0) output.WriteLine($"{set} L{number}: chr_wait_animation {args[0]}: no {string.Join(", ", lacking)}");
                }
            }
            Assert.All(types, t => Assert.True(AnimationTypeNames.Type(t) is not null, t));
            Assert.All(states, s => Assert.True(AnimationTypeNames.State(s) is not null, s));
            foreach (var name in new[] { "reload_rifle", "Autopistol_Recoil", "throw_forward_punch" }) Assert.Contains(name, types);
            Assert.Contains("run_slide", states);
            output.WriteLine($"{set}: {types.Count} types ({string.Join(", ", types.Order())}), states {string.Join(", ", states)}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_chr_animate_name_exists_on_its_characters_class_and_every_envanim_exists()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                var animate = Calls(level, "chr_animate", "chr_animate_block");
                foreach (var (_, args) in animate)
                {
                    string? className = ClassOf(level, args[0]);
                    Assert.True(className is not null, args[0]);
                    Assert.True(level.Setups[className!].Moves.Find(args[1]) is not null, $"{args[0]} ({className}) {args[1]}");
                }
                var envanim = Calls(level, "chr_envanim", "chr_envanim_block");
                Assert.All(envanim, c => Assert.True(level.Objects.Animations.ContainsKey(c.Args[1]), c.Args[1]));
                output.WriteLine($"{set} L{number}: {animate.Count} chr_animate calls ({animate.Select(c => c.Args[1]).Distinct().Count()} names), " +
                                 $"{envanim.Count} chr_envanim calls ({string.Join(", ", envanim.Select(c => c.Args[1]).Distinct())})");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_cutscene_animations_of_levels_3_8_and_13_are_found_outside_the_characters_classes()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int number in new[] { 3, 8, 13 })
            {
                using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
                var animate = Calls(level, "chr_animate", "chr_animate_block");
                int elsewhere = 0;
                foreach (var (_, args) in animate)
                {
                    string? className = ClassOf(level, args[0]);
                    if (className is not null && level.Setups.TryGetValue(className, out var setup) && setup.Moves.Find(args[1]) is not null) continue;
                    Assert.True(level.ScriptAnimations.ContainsKey(args[1]), $"{args[0]} {args[1]}");
                    elsewhere++;
                }
                Assert.True(elsewhere > 0);
                output.WriteLine($"{set} L{number}: {animate.Count} chr_animate calls, {elsewhere} played from another class or a lone TRAM");
            }
        }
    }
}
