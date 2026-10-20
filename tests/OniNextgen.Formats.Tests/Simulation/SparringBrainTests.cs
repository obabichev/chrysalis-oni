using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The sparring partner (spec §3.1, Done-when 5) on Konoko's synthetic set.</summary>
public class SparringBrainTests
{
    private static (CombatDriver D, Fighter Konoko, Fighter Partner, SparringBrain Brain) Spar(float distance, SparringSettings settings,
        FighterSetup? partner = null)
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var p = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate, setup: partner);
        var brain = new SparringBrain(settings);
        p.Brain = brain;
        return (d, k, p, brain);
    }

    [Fact]
    public void It_walks_up_and_fights_back_with_its_own_moves()
    {
        var (d, k, p, brain) = Spar(60, new SparringSettings { Aggression = 1 });
        var attacks = new HashSet<string>();
        bool approached = false;
        d.Run(900, _ =>
        {
            if (p.Controller.Animation.IsAttack) attacks.Add(p.Controller.Animation.ShortName);
            approached |= brain.Activity == "approaching";
        });
        Assert.True(approached);
        Assert.True(k.Health < 200, "Konoko should have been hurt");
        Assert.True(attacks.Count >= 3, $"attacks used: {string.Join(", ", attacks)}");
        Assert.Same(k, p.Target);
    }

    [Fact]
    public void A_passive_partner_never_attacks_or_moves_but_faces_her_and_blocks()
    {
        var (d, k, p, brain) = Spar(12, new SparringSettings { Passive = true });
        d.Run(120);
        Assert.Equal(new Vector3(0, 0, 12), p.Position);
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Punch: t % 40 == 0, Target: p);
        var outcomes = new List<HitOutcome>();
        d.Run(400, w => outcomes.AddRange(w.Hits.Where(h => h.Attacker == k).Select(h => h.Outcome)));
        Assert.Equal(200, k.Health);
        Assert.NotEmpty(outcomes);
        Assert.All(outcomes, o => Assert.Equal(HitOutcome.Blocked, o));
        Assert.Equal("guarding (passive)", brain.Activity);
    }

    [Fact]
    public void Knocked_down_it_lies_dazed_for_its_class_time_then_gets_up_the_first_way_it_can()
    {
        var dazed = CombatDriver.Konoko;
        var setup = new FighterSetup
        {
            Name = "dazed", Moves = dazed.Moves, Shape = dazed.Shape, Stats = CombatStats.Konoko with { DazedMin = 40, DazedMax = 40 },
        };
        var (d, k, p, brain) = Spar(30, new SparringSettings { Passive = true }, setup);
        p.Controller.TryStart(T.KnockdownHead, force: true);
        int lying = 0, up = 0;
        d.Run(150, w =>
        {
            if (lying == 0 && p.Controller.Animation.ShortName == "KONCOMfallen_back") lying = w.Tick;
            if (up == 0 && p.Controller.Animation.ShortName == "KONCOMgetup_fw") up = w.Tick;
        });
        // It sees itself lying from the next tick on, waits its 40 dazed ticks, then gets up the R-Getup way (Run first).
        Assert.Equal(lying + 1 + 40, up);

        // A class without the movement get-ups (like the comguys) gets up kicking.
        var kicker = new FighterSetup
        {
            Name = "kicker", Shape = dazed.Shape, Stats = setup.Stats,
            Moves = new MovementSet(dazed.Moves.Animations.Where(a => !(a.FromState == S.FallenBack && !a.IsAttack && a.Type != T.HitFallen && a.Type != T.Stand))),
        };
        var (e, x, y, _) = Spar(30, new SparringSettings { Passive = true }, kicker);
        y.Controller.TryStart(T.KnockdownHead, force: true);
        var played = new List<string>();
        e.Run(150, _ => played.Add(y.Controller.Animation.ShortName));
        Assert.Contains("KONCOMgetup_kick_fw", played);
    }

    [Fact]
    public void A_cautious_partner_blocks_some_of_her_attacks()
    {
        var (d, k, p, _) = Spar(12, new SparringSettings { Aggression = 0, Seed = 3 });
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Punch: t % 45 == 0, Target: p);
        var outcomes = new List<HitOutcome>();
        d.Run(900, w => outcomes.AddRange(w.Hits.Where(h => h.Attacker == k).Select(h => h.Outcome)));
        Assert.Contains(HitOutcome.Blocked, outcomes);
    }

    [Fact]
    public void A_guard_intent_raises_the_block_and_lowers_it_when_released()
    {
        var (d, k, p, _) = Spar(30, new SparringSettings { Passive = true });
        p.Brain = new DelegateBrain((w, self) => new CombatIntent(MovementIntent.None, Target: k, Guard: w.Tick <= 40));
        var played = new List<string>();
        d.Run(60, _ => played.Add(p.Controller.Animation.ShortName));
        Assert.Equal("KONCOMblock1", played[0]);
        Assert.All(played.Skip(6).Take(34), n => Assert.Equal("KONCOMblock1_id", n));   // held while guarding
        Assert.Contains("KONCOMblock1_end", played.Skip(40));
    }

    [Fact]
    public void When_its_opponent_dies_it_stops_and_it_takes_on_the_next_one()
    {
        var (d, k, p, brain) = Spar(20, new SparringSettings { Aggression = 1 });
        d.Run(30);
        d.World.Remove(k);
        var corpse = d.Add(new Vector3(0, 0, 0), 0, health: 0);                 // a dead body where she stood
        d.Run(60);
        Assert.Equal("idle", brain.Activity);
        Assert.Null(p.Target);
        var next = d.Add(new Vector3(40, 0, 20), -MathF.PI / 2);
        d.Run(5);
        Assert.Same(next, p.Target);
        Assert.False(corpse.Alive);
    }

    [Fact]
    public void The_same_seed_fights_the_same_fight()
    {
        static List<(Vector3, string, int)> Fight()
        {
            var (d, k, p, _) = Spar(40, new SparringSettings { Aggression = 0.7f, Seed = 9 });
            k.Brain = new SparringBrain(new SparringSettings { Aggression = 0.4f, Seed = 4 });
            var trace = new List<(Vector3, string, int)>();
            d.Run(900, w => trace.AddRange(w.Fighters.Select(f => (f.Position, f.Controller.Animation.Name, f.Health))));
            return trace;
        }
        var first = Fight();
        Assert.Equal(first, Fight());
        Assert.Contains(first, e => e.Item3 < 200);                         // and they did fight
    }
}
