using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.MeleeSamples;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Attack tokens and spacing (ruling D8, ai.md §4.2 "Tokens and spacing"): <see cref="MeleeTokens"/> and <see cref="MeleeAi"/> on Konoko's synthetic set.</summary>
public class MeleeTokenTests
{
    /// <summary>
    /// MELE 39's numbers with two combos and a circle as actions and a spacing list like MELE 39's (pause, both circles
    /// with a closeness angle of 120°, a retreat to 30 and an advance to 25).
    /// </summary>
    private static MeleeProfile Gang() => Profile(
            Technique("Punch_Cmbo", 80, Close(0, 15, 5), Attack("P"), Attack("PP"), Attack("PPP"), Pause(0.5f)),
            Technique("Kick", 60, Close(0, 15, 5), Attack("K"), Pause(0.5f)),
            Technique("Circle", 20, Circle(true, 0.8f, 120, 0)))
        with
        {
            Spacing = new[]
            {
                Technique("Pause", 80, Pause(0.8f)),
                Technique("Circle Left", 40, Circle(true, 0.8f, 120, 0)),
                Technique("Circle Right", 40, Circle(false, 0.8f, 120, 0)),
                Technique("Retreat", 20, Retreat(1, 30, 14.5f)),
                Technique("Advance", 10, Advance(1, 25, 12.5f)),
            },
        };

    /// <summary>
    /// Konoko standing at the origin (health 100,000) and <paramref name="count"/> melee AIs with <paramref name="profile"/>
    /// spread round her at <paramref name="distance"/>, facing her, sharing the world's tokens.
    /// </summary>
    private static (CombatDriver D, Fighter Her, List<(Fighter Ai, MeleeAi Melee)> Ais) Surround(int count, MeleeProfile profile, int seed = 1,
        float distance = 20)
    {
        var d = new CombatDriver();
        var her = d.Add(Vector3.Zero, 0, health: 100_000);
        var kit = MeleeKit.Compile(profile, CombatDriver.Konoko.Moves);
        var ais = new List<(Fighter, MeleeAi)>();
        for (int i = 0; i < count; i++)
        {
            float angle = 2 * MathF.PI * i / count;
            var melee = new MeleeAi(kit, MeleeSettings.Normal, new Random(seed * 100 + i)) { Tokens = d.World.MeleeTokens };
            var ai = d.World.Spawn(CombatDriver.Konoko, new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * distance, angle + MathF.PI,
                new DelegateBrain((w, self) => melee.Think(w, self, her)), Teams.Syndicate);
            ais.Add((ai, melee));
        }
        return (d, her, ais);
    }

    /// <summary>Fighters to hand tokens out among (standing still; only their identity matters).</summary>
    private static (CombatDriver D, Fighter[] F) Fighters(int count)
    {
        var d = new CombatDriver();
        var f = Enumerable.Range(0, count).Select(i => d.Add(new Vector3(i * 20, 0, 0), 0)).ToArray();
        return (d, f);
    }

    private static bool Attacking(Fighter f) => f.Controller.Animation.IsAttack || f.Controller.Animation.Has(AnimationFlags.ThrowSource);

    [Fact]
    public void Two_tokens_per_target_and_the_third_attacker_waits()
    {
        var (_, f) = Fighters(4);
        var (t, a, b, c) = (f[0], f[1], f[2], f[3]);
        var tokens = new MeleeTokens();
        Assert.Equal(2, tokens.Count);
        foreach (var x in new[] { a, b, c }) tokens.Join(x, t);
        Assert.Equal(3, tokens.Attackers(t));
        Assert.Equal(new[] { a, b, c }, tokens.Members(t));
        Assert.Same(t, tokens.TargetOf(c));
        Assert.True(tokens.Request(a, 0));
        Assert.True(tokens.Request(b, 0));
        Assert.False(tokens.Request(c, 0));
        Assert.Equal(new[] { a, b }, tokens.Holders(t));
        Assert.False(tokens.Holds(c));
        Assert.True(tokens.Request(a, 10));   // a holder keeps its token
        tokens.Join(a, t);                    // joining the same fight again changes nothing
        Assert.True(tokens.Holds(a));
        // Outside a fight, or with tokens switched off, everyone may attack.
        Assert.True(tokens.Request(t, 0));
        tokens.Enabled = false;
        Assert.True(tokens.Request(c, 0));
        Assert.False(tokens.Holds(c));
    }

    [Fact]
    public void A_token_lasts_180_ticks_plus_10_per_damage_dealt_minus_6_per_damage_taken()
    {
        var (_, f) = Fighters(3);
        var (t, a, b) = (f[0], f[1], f[2]);
        var tokens = new MeleeTokens { Count = 1 };
        tokens.Join(a, t);
        tokens.Join(b, t);
        Assert.True(tokens.Request(a, 0));
        Assert.Equal(180, tokens.ExpiresAt(a));
        tokens.Damaged(a, t, 5);
        Assert.Equal(230, tokens.ExpiresAt(a));
        tokens.Damaged(t, a, 5);
        Assert.Equal(200, tokens.ExpiresAt(a));
        tokens.Damaged(b, t, 5);              // b holds none: nothing changes
        Assert.Equal(-1, tokens.ExpiresAt(b));
        Assert.True(tokens.Request(a, 199));
        Assert.False(tokens.Request(a, 200)); // run out, and b waits: it passes on
        Assert.True(tokens.Request(b, 200));
        Assert.Equal(380, tokens.ExpiresAt(b));

        // In the world: a 4-point jab by a holder lengthens its token by 40 ticks, and shortens its victim's by 24.
        var (d, x, y) = CombatDriver.Duel(12);
        var world = d.World.MeleeTokens;
        world.Join(x, y);
        world.Join(y, x);
        Assert.True(world.Request(x, 0));
        Assert.True(world.Request(y, 0));
        x.Controller.TryStart(T.Punch, force: true);
        HitEvent? hit = null;
        d.Run(30, w => hit ??= w.Hits.FirstOrDefault(h => h.Damage > 0));
        Assert.Equal((HitOutcome.Hit, 4), (hit!.Outcome, hit.Damage));
        Assert.Equal((220, 156), (world.ExpiresAt(x), world.ExpiresAt(y)));
    }

    [Fact]
    public void An_expired_token_passes_only_when_someone_waits()
    {
        var (_, f) = Fighters(4);
        var (t, a, b, c) = (f[0], f[1], f[2], f[3]);
        var tokens = new MeleeTokens();
        tokens.Join(a, t);
        tokens.Join(b, t);
        Assert.True(tokens.Request(a, 0));
        Assert.True(tokens.Request(b, 0));
        Assert.True(tokens.Request(a, 300));   // run out, nobody waits: renewed
        Assert.Equal(480, tokens.ExpiresAt(a));
        tokens.Release(a);                     // nobody to give it to: kept
        Assert.True(tokens.Holds(a));
        tokens.Join(c, t);
        Assert.False(tokens.Request(c, 300));
        Assert.True(tokens.Request(a, 479));
        Assert.False(tokens.Request(a, 480));
        Assert.True(tokens.Request(c, 480));
        Assert.Equal(new[] { b, c }, tokens.Holders(t));
        tokens.Release(b);                     // a waits now: b's goes
        Assert.Equal(new[] { c }, tokens.Holders(t));
        Assert.True(tokens.Request(a, 481));
    }

    [Fact]
    public void A_dead_or_removed_holder_returns_its_token_at_once()
    {
        var (d, f) = Fighters(4);
        var (t, a, b, c) = (f[0], f[1], f[2], f[3]);
        var tokens = d.World.MeleeTokens;
        foreach (var x in new[] { a, b, c }) tokens.Join(x, t);
        Assert.True(tokens.Request(a, 0));
        Assert.True(tokens.Request(b, 0));
        a.SetHealth(0);
        d.Run(1);
        Assert.Equal(new[] { b, c }, tokens.Members(t));
        Assert.True(tokens.Request(c, d.World.Tick));
        d.World.Remove(b);                     // at once, without a step
        Assert.Equal(new[] { c }, tokens.Members(t));
        Assert.Null(tokens.TargetOf(b));
        // A dead target ends its fight.
        t.SetHealth(0);
        d.Run(1);
        Assert.Equal(0, tokens.Attackers(t));
        Assert.Null(tokens.TargetOf(c));
        Assert.False(tokens.Holds(c));
    }

    [Fact]
    public void Tokens_are_per_target()
    {
        var (_, f) = Fighters(7);
        var (t1, t2) = (f[0], f[1]);
        var tokens = new MeleeTokens();
        foreach (var x in f[2..5]) tokens.Join(x, t1);
        foreach (var x in f[5..7]) tokens.Join(x, t2);
        foreach (var x in f[2..7]) tokens.Request(x, 0);
        Assert.Equal(new[] { f[2], f[3] }, tokens.Holders(t1));
        Assert.Equal(new[] { f[5], f[6] }, tokens.Holders(t2));
        tokens.Join(f[4], t2);                 // the waiter changes targets: t2's tokens are taken
        Assert.Equal((2, 3), (tokens.Attackers(t1), tokens.Attackers(t2)));
        Assert.False(tokens.Request(f[4], 1));
        tokens.Join(f[2], t2);                 // a holder changes targets: its token stays with t1's fight
        Assert.Equal(new[] { f[3] }, tokens.Holders(t1));
        Assert.False(tokens.Holds(f[2]));
    }

    [Fact]
    public void Gunmen_do_not_take_tokens()
    {
        // A sparring partner shooting her with a pistol and two melee AIs: the gunman never joins her fight; both melee
        // AIs hold a token.
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var her = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed, health: 100_000);
        var gunman = d.Add(new Vector3(0, 0, -100), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        gunman.Arm(new Weapon(WeaponClasses.Pistol(), WeaponClasses.Pistol().Data.MaxShots, true));
        gunman.Brain = new SparringBrain(new SparringSettings { Aggression = 1, Seed = 3 });
        var kit = MeleeKit.Compile(Gang(), CombatDriver.Konoko.Moves);
        var melee = new List<Fighter>();
        for (int i = 0; i < 2; i++)
        {
            var ai = new MeleeAi(kit, MeleeSettings.Normal, new Random(i)) { Tokens = d.World.MeleeTokens };
            melee.Add(d.World.Spawn(CombatDriver.Konoko, new Vector3(i == 0 ? 20 : -20, 0, 0), i == 0 ? -MathF.PI / 2 : MathF.PI / 2,
                new DelegateBrain((w, self) => ai.Think(w, self, her)), Teams.Syndicate));
        }
        var tokens = d.World.MeleeTokens;
        bool bothHeld = false;
        d.Run(300, _ =>
        {
            Assert.DoesNotContain(gunman, tokens.Members(her));
            Assert.False(tokens.Holds(gunman));
            bothHeld |= melee.All(tokens.Holds);
        });
        Assert.True(gunman.Weapon!.ShotsFired > 0, "the gunman should shoot");
        Assert.Equal(melee, tokens.Members(her));
        Assert.True(bothHeld);
    }

    [Fact]
    public void Without_a_token_the_ai_picks_spacing_and_keeps_its_distance()
    {
        // No tokens at all: the AI 20 units away only ever spaces (pause, circles, retreat, advance), never attacks, and
        // keeps its distance: retreats to 30 + 14.5, advances to 25 − 12.5 (a run's slide into a circle takes it nearer).
        var (d, her, ais) = Surround(1, Gang());
        d.World.MeleeTokens.Count = 0;
        var (ai, melee) = ais[0];
        var activities = new HashSet<string>();
        float nearest = float.MaxValue, sum = 0;
        d.Run(900, _ =>
        {
            Assert.False(Attacking(ai), $"attacks at tick {d.World.Tick}");
            if (melee.Current is { } t) Assert.Equal(MeleeList.Spacing, t.List);
            activities.Add(melee.Activity);
            float distance = Vector2.Distance(ai.Ground, her.Ground);
            nearest = MathF.Min(nearest, distance);
            sum += distance;
        });
        Assert.Equal(new[] { "advance", "circle left", "circle right", "pause", "retreat" }, activities.Order());
        Assert.True(nearest >= 7.5f, $"came within {nearest:0.0} units");
        Assert.InRange(sum / 900, 25, 45);

        // With tokens it attacks from the same start.
        (d, _, ais) = Surround(1, Gang());
        bool attacked = false;
        d.Run(300, _ => attacked |= Attacking(ais[0].Ai));
        Assert.True(attacked);
    }

    [Fact]
    public void Spacing_avoids_the_angles_of_attackers_ahead()
    {
        var kit = MeleeKit.Compile(Gang(), CombatDriver.Konoko.Moves);
        CompiledTechnique Spacing(string name) => kit.Spacing.Single(t => t.Name == name);
        var (left, right) = (Spacing("Circle Left"), Spacing("Circle Right"));
        var s = new MeleeSituation(20, 0, 0, 0, TargetGuard.Open, false, false, false, true, false, false, 0);
        float W(CompiledTechnique t, params (float, float, bool)[] others) => MeleeChooser.SpacingWeight(t, s, others);

        Assert.Equal(1, W(right));
        Assert.Equal(1, W(Spacing("Pause")));
        // At the same distance, 15° round to the right: in the way of a right circle (1 − 1), behind a left one (1 + 1).
        Assert.Equal(0, W(right, (20, 15, false)));
        Assert.Equal(2, W(left, (20, 15, false)));
        // 60° ahead within the closeness angle of 120°: 1 − (1 − (60 − 30) / (120 − 30)).
        Assert.Equal(1f / 3, W(right, (20, 60, false)), 4);
        // Outside the closeness angle, or farther away holding a token: no matter.
        Assert.Equal(1, W(right, (20, 150, false)));
        Assert.Equal(1, W(right, (50, 25, true)));
        // At another distance: nearly in line (within 20°) does not count, beyond it does.
        Assert.Equal(1, W(right, (50, 15, false)));
        Assert.Equal(0, W(right, (50, 25, false)));
        // Two attackers ahead are worse than one; the factor never goes below 0.
        Assert.Equal(0, W(right, (20, 15, false), (20, 40, false)));
        // Advance and retreat by the spacing ranges: (distance − 25) / 12.5 beyond 25; (30 − distance) / 14.5 within 30.
        Assert.Equal(0, W(Spacing("Advance")));
        Assert.Equal(10 / 14.5f, W(Spacing("Retreat")), 4);
        s = s with { Distance = 40 };
        Assert.Equal(1.2f, W(Spacing("Advance")), 4);
        Assert.Equal(0, W(Spacing("Retreat")));
        // An attack has no place in spacing.
        var attack = MeleeKit.Compile(Gang() with { Spacing = new[] { Technique("Jab", 10, Attack("P")) } }, CombatDriver.Konoko.Moves).Spacing[0];
        Assert.Equal(0, W(attack));
    }

    [Fact]
    public void The_bsl_variables_change_the_count_and_switch_spacing_off()
    {
        var world = LevelWorlds.Box("func void main(void) { }");
        world.Start();
        world.Step();
        var tokens = world.Combat.MeleeTokens;
        Assert.Equal((2, true, true), (tokens.Count, tokens.Enabled, tokens.Weights));
        world = LevelWorlds.Box("func void main(void) { ai2_spacing_cookies = 3; ai2_spacing_enable = 0; ai2_spacing_weights = 0; }");
        world.Start();
        world.Step();
        world.Step();
        tokens = world.Combat.MeleeTokens;
        Assert.Equal((3, false, false), (tokens.Count, tokens.Enabled, tokens.Weights));
    }

    [Fact]
    public void Four_thugs_on_one_target_never_have_more_than_two_attacking()
    {
        // Review Focus 4: four AIs round a standing Konoko for 3,000 ticks. Knocked down, she gets up at once (forwards):
        // nobody attacks a lying target (Task 11, ruling "The connect test").
        var (d, her, ais) = Surround(4, Gang());
        d.Scripts[her.Id] = _ => new CombatIntent(new MovementIntent(Reactions.StanceOf(her.Controller) == Stance.Fallen ? new Vector2(0, 1) : Vector2.Zero));
        var tokens = d.World.MeleeTokens;
        var held = new HashSet<Fighter>();
        var attacked = new HashSet<Fighter>();
        int most = 0;
        d.Run(3000, _ =>
        {
            int attacking = ais.Count(x => Attacking(x.Ai));
            int inTechnique = ais.Count(x => x.Melee.Current?.Has(TechniqueTraits.NeedsToken) == true);
            Assert.True(attacking <= 2, $"{attacking} attacking at tick {d.World.Tick}");
            Assert.True(inTechnique <= 2, $"{inTechnique} in damaging techniques at tick {d.World.Tick}");
            Assert.True(tokens.Holders(her).Count <= 2);
            most = Math.Max(most, attacking);
            foreach (var (ai, _) in ais)
            {
                if (tokens.Holds(ai)) held.Add(ai);
                if (Attacking(ai)) attacked.Add(ai);
            }
        });
        Assert.Equal(4, tokens.Attackers(her));
        Assert.Equal(2, most);
        Assert.Equal(4, held.Count);
        Assert.Equal(4, attacked.Count);
    }
}
