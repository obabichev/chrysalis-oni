using System.Numerics;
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

    /// <summary>Konoko and a striker from AE level 1, loaded once for the duel oracles.</summary>
    private static readonly Lazy<(CombatClass Konoko, CombatClass Striker)> Level1 = new(() =>
    {
        using var data = GameData.Open(RealData.DataSets().First().Folder);
        var classes = CombatClassLoader.LoadPlaced(data, 1);
        return (classes.First(c => c.Name == "konoko_generic"), classes.First(c => c.Name == "striker_easy_1"));
    });

    /// <summary>Konoko at the origin facing +Z, a striker <paramref name="distance"/> ahead (negative: behind) facing her.</summary>
    private static (CombatWorld World, Fighter Konoko, Fighter Striker) Duel(float distance, float strikerFacing = MathF.PI)
    {
        var world = new CombatWorld(BoxCollisionWorld.Flat());
        var konoko = world.Spawn(FighterSetup.From(Level1.Value.Konoko), Vector3.Zero, 0, IdleBrain.Instance, team: 0);
        var striker = world.Spawn(FighterSetup.From(Level1.Value.Striker), new Vector3(0, 0, distance), strikerFacing, IdleBrain.Instance, team: 1);
        return (world, konoko, striker);
    }

    private static List<HitEvent> Jab(CombatWorld world, Fighter konoko, int ticks = 30)
    {
        konoko.Brain = new DelegateBrain((w, _) => new CombatIntent(MovementIntent.None, Punch: w.Tick == 1));
        var hits = new List<HitEvent>();
        for (int i = 0; i < ticks; i++)
        {
            world.Step();
            hits.AddRange(world.Hits);
        }
        return hits;
    }

    [RealDataFact(RealData.AeVar)]
    public void Konokos_jab_reaches_a_striker_where_the_survey_says()
    {
        var (near, konoko, striker) = Duel(12);
        var hit = Assert.Single(Jab(near, konoko));
        Assert.Equal("KONCOMcomb_p", hit.Attack.ShortName);
        Assert.InRange(hit.Frame, 8, 11);
        Assert.Equal(4, hit.Damage);
        Assert.Equal(36, striker.Health);

        var (far, k2, s2) = Duel(23);
        Assert.Empty(Jab(far, k2));
        var (behind, k3, s3) = Duel(-12, strikerFacing: 0);
        Assert.Empty(Jab(behind, k3));
        Assert.Equal((40, 40), (s2.Health, s3.Health));
    }

    /// <summary>Konoko attacks with <paramref name="type"/> (from <paramref name="from"/>); the striker guards (locked on her) or not.</summary>
    private static HitEvent? Strike(Formats.Templates.AnimationType type, bool guard, Formats.Templates.AnimationState from = Formats.Templates.AnimationState.Standing,
        float strikerTurn = 0, float distance = 12)
    {
        var (world, konoko, striker) = Duel(distance);
        if (guard) striker.Brain = new DelegateBrain((_, _) => new CombatIntent(MovementIntent.None, Target: konoko));
        for (int i = 0; i < 40; i++) world.Step();
        if (strikerTurn != 0)
        {
            striker.Brain = IdleBrain.Instance;
            striker.Controller.SetFacing(MathF.PI + strikerTurn * MathF.PI / 180);
        }
        konoko.Controller.TryStart(type, from, force: true);
        for (int i = 0; i < 80; i++)
        {
            world.Step();
            if (world.Hits.Count > 0) return world.Hits[0];
        }
        return null;
    }

    [RealDataFact(RealData.AeVar)]
    public void A_striker_follows_the_block_rule()
    {
        var blocked = Strike(Formats.Templates.AnimationType.Punch, guard: true)!;
        Assert.Equal((HitOutcome.Blocked, 0), (blocked.Outcome, blocked.Damage));
        Assert.StartsWith("STRCOMblock", blocked.Victim.Controller.Animation.ShortName);
        Assert.Equal(8, blocked.Part.StunLength);
        Assert.Equal(HitOutcome.Hit, Strike(Formats.Templates.AnimationType.Punch, guard: false)!.Outcome);        // plain idle
        Assert.Equal(HitOutcome.Hit, Strike(Formats.Templates.AnimationType.Punch, guard: true, strikerTurn: 30)!.Outcome);
        Assert.Equal(HitOutcome.Hit, Strike(Formats.Templates.AnimationType.Kick3Fw, guard: true)!.Outcome);       // Unblockable
        var low = Strike(Formats.Templates.AnimationType.KickLow, guard: true, Formats.Templates.AnimationState.Crouch)!;
        Assert.Equal(("KONCOMcrouch_kick1", HitOutcome.Hit), (low.Attack.ShortName, low.Outcome));              // Low
        var heavy = Strike(Formats.Templates.AnimationType.Punch, guard: true, Formats.Templates.AnimationState.CrouchStart, distance: 20)!;
        Assert.Equal("KONCOMpunch_heavy", heavy.Attack.ShortName);
        Assert.Equal((HitOutcome.Blocked, 10), (heavy.Outcome, heavy.Damage));                                   // HalfDamage
    }
}
