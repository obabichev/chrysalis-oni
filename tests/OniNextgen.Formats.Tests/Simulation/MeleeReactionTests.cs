using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.MeleeSamples;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Noticing, dodging and blocking (ai.md §4.2 "Defence", combat.md §5 "The AI's block roll"): <see cref="MeleeAi"/> on Konoko's synthetic set.</summary>
public class MeleeReactionTests
{
    private static readonly DifficultyFactors Normal = DifficultyFactors.Normal;
    private static readonly DifficultyFactors Easy = new(0.7f, 0.6f, 0.8f, 1, 1, 1);
    private static readonly DifficultyFactors Hard = new(1.4f, 1.3f, 1.5f, 1, 1, 1);

    /// <summary>MELE 39's numbers without dodging and with a sure block: every noticed attack is blocked.</summary>
    private static readonly MeleeProfile Blocker = Profile() with { DodgeBase = 0, DodgeExtra = 0, BlockSingle = 100 };

    /// <summary>
    /// Konoko (the attacker, driven by the test) at the origin facing +Z and a melee AI with <paramref name="profile"/> (no
    /// actions: it only defends) <paramref name="distance"/> ahead facing her, its block filter on; after a second it is in
    /// combat and turned to her. The filter counts the times it is asked.
    /// </summary>
    private static (CombatDriver D, Fighter Her, Fighter Ai, MeleeAi Melee, Func<int> Asked) Defender(MeleeProfile profile, float distance = 8,
        int seed = 1, IMeleeGround? ground = null, float facing = MathF.PI, int settle = 60)
    {
        var d = new CombatDriver();
        var her = d.Add(Vector3.Zero, 0);
        var melee = new MeleeAi(MeleeKit.Compile(profile, CombatDriver.Konoko.Moves), MeleeSettings.Normal, new Random(seed)) { Ground = ground };
        var ai = d.World.Spawn(CombatDriver.Konoko, new Vector3(0, 0, distance), facing, new DelegateBrain((w, self) => melee.Think(w, self, her)),
            Teams.Syndicate);
        int asked = 0;
        ai.BlockFilter = attacker =>
        {
            asked++;
            return melee.BlockRoll(ai, attacker);
        };
        d.Run(settle);
        return (d, her, ai, melee, () => asked);
    }

    /// <summary>Runs until the first hit on <paramref name="victim"/> (at most <paramref name="ticks"/>).</summary>
    private static HitEvent? FirstHit(CombatDriver d, Fighter victim, int ticks = 60)
    {
        HitEvent? first = null;
        d.Run(ticks, w => first ??= w.Hits.FirstOrDefault(h => h.Victim == victim));
        return first;
    }

    [Fact]
    public void Chances_follow_the_profile_and_difficulty()
    {
        var thug = Profile();
        Assert.Equal(100f, MeleeAi.NoticeChance(thug, Normal));
        Assert.Equal(10f, MeleeAi.DodgeChance(thug, 0, Normal));
        Assert.Equal(22.5f, MeleeAi.DodgeChance(thug, 15, Normal));
        Assert.Equal(35f, MeleeAi.DodgeChance(thug, 30, Normal));
        Assert.Equal(35f, MeleeAi.DodgeChance(thug, 50, Normal));
        Assert.Equal(new[] { 25f, 20f, 15f, 10f, 10f }, new[] { 1, 2, 3, 4, 6 }.Select(n => MeleeAi.BlockChance(thug, n, Normal)));

        Assert.Equal(70f, MeleeAi.NoticeChance(thug, Easy), 3);
        Assert.Equal(28f, MeleeAi.DodgeChance(thug, 30, Easy), 3);
        Assert.Equal(15f, MeleeAi.BlockChance(thug, 1, Easy), 3);
        Assert.Equal(100f, MeleeAi.NoticeChance(thug, Hard));   // 140 capped
        Assert.Equal(52.5f, MeleeAi.DodgeChance(thug, 30, Hard), 3);
        Assert.Equal(32.5f, MeleeAi.BlockChance(thug, 1, Hard), 3);
        Assert.Equal(100f, MeleeAi.BlockChance(thug with { BlockSingle = 90 }, 1, Hard));
    }

    [Fact]
    public void Notice_is_rolled_once_per_opponent_attack_and_a_low_attack_is_blocked_crouching()
    {
        // She mashes punch: a press every 8 ticks, so a new attack (and combo step) starts again and again.
        var (d, her, ai, melee, _) = Defender(Blocker);
        d.Scripts[her.Id] = t => new CombatIntent(MovementIntent.None, Punch: t % 8 == 0, Target: ai);
        int attacks = 0, transitions = her.Controller.Transitions;
        d.Run(400, _ =>
        {
            if (her.Controller.Transitions != transitions && her.Controller.Animation.IsAttack) attacks++;
            transitions = her.Controller.Transitions;
        });
        Assert.True(attacks >= 10, $"{attacks} attacks");
        Assert.Equal(attacks, melee.Noticed);   // notice 100 %: once per attack, never per tick
        Assert.Equal(attacks, melee.Blocks);

        // A low kick (KONCOMkick_low1, Low): it blocks crouching, and the kick is blocked.
        (d, her, ai, melee, var asked) = Defender(Blocker);
        her.Controller.TryStart(T.KickLow, force: true);
        bool crouched = false;
        HitEvent? hit = null;
        d.Run(40, w =>
        {
            crouched |= ai.Intent.Move.Crouch && Reactions.StanceOf(ai.Controller) == Stance.Crouching;
            hit ??= w.Hits.FirstOrDefault(h => h.Victim == ai);
        });
        Assert.True(crouched);
        Assert.Equal(MeleeReaction.Blocked, melee.LastReaction);
        Assert.Equal(HitOutcome.Blocked, hit!.Outcome);
        Assert.Equal(1, asked());
    }

    /// <summary>Ground where nothing may move (the AI keeps its distance).</summary>
    private sealed class Nowhere : IMeleeGround
    {
        public bool Walkable(Fighter self, Vector3 from, Vector3 to) => false;
    }

    [Fact]
    public void A_noticed_attack_that_cannot_reach_draws_no_reaction()
    {
        var (d, her, ai, melee, _) = Defender(Blocker, distance: 40, ground: new Nowhere());
        her.Controller.TryStart(T.Punch, force: true);
        d.Run(20, _ => Assert.False(ai.Intent.Guard));
        Assert.Equal(1, melee.Noticed);
        Assert.Equal((0, 0, MeleeReaction.None), (melee.Blocks, melee.Dodges, melee.LastReaction));
    }

    /// <summary>Ground where nothing may go farther from the origin (where she stands).</summary>
    private sealed class NoBackingOff : IMeleeGround
    {
        public bool Walkable(Fighter self, Vector3 from, Vector3 to) => new Vector2(to.X, to.Z).Length() <= new Vector2(from.X, from.Z).Length();
    }

    [Fact]
    public void A_dodge_picks_an_evade_that_does_not_end_nearer_and_is_walkable()
    {
        // Sure to dodge; the forward roll (80) would end nearer her, so the backward one (20) is taken.
        var dodger = Profile() with
        {
            DodgeBase = 100,
            Reactions = new[] { Technique("Roll Forward", 80, Evade("RollForward")), Technique("Roll Back", 20, Evade("RollBackward")) },
        };
        var (d, her, ai, melee, _) = Defender(dodger, distance: 12);
        her.Controller.TryStart(T.Punch, force: true);
        var started = new List<T>();
        int transitions = ai.Controller.Transitions;
        d.Run(20, _ =>
        {
            if (ai.Controller.Transitions != transitions) started.Add(ai.Controller.Animation.Type);
            transitions = ai.Controller.Transitions;
        });
        Assert.Contains(T.CrouchBack, started);
        Assert.DoesNotContain(T.CrouchForward, started);
        Assert.Equal((1, 0, MeleeReaction.Dodged), (melee.Dodges, melee.Blocks, melee.LastReaction));

        // With no room behind it, it blocks instead.
        (d, her, ai, melee, _) = Defender(dodger, distance: 12, ground: new NoBackingOff());
        her.Controller.TryStart(T.Punch, force: true);
        d.Run(5);
        Assert.Equal((0, 1, MeleeReaction.Blocked), (melee.Dodges, melee.Blocks, melee.LastReaction));
        Assert.True(ai.Intent.Guard);
    }

    [Fact]
    public void The_block_stance_is_held_until_the_attack_s_last_active_frame()
    {
        // KONCOMcomb_k: 30 frames, its kick active on frames 11–13.
        var (d, her, ai, melee, _) = Defender(Blocker);
        her.Controller.TryStart(T.Kick, force: true);
        var kick = her.Controller.Animation;
        var guarded = new List<(int SeenFrame, bool Guard)>();
        for (int i = 0; i < 30; i++)
        {
            int seen = ReferenceEquals(her.Controller.Animation, kick) ? her.Controller.PoseFrame : -1;
            d.Run(1);
            guarded.Add((seen, ai.Intent.Guard));
        }
        Assert.True(guarded[0].Guard);
        Assert.All(guarded.Where(g => g.SeenFrame is >= 0 and <= 13), g => Assert.True(g.Guard, $"frame {g.SeenFrame}"));
        Assert.All(guarded.Where(g => g.SeenFrame > 13 || g.SeenFrame < 0), g => Assert.False(g.Guard, $"frame {g.SeenFrame}"));
        Assert.False(melee.Blocking);
    }

    [Fact]
    public void Hits_from_behind_the_block_angle_are_never_blocked()
    {
        // It stands 8 units ahead with its back to her; she jabs at once (active from frame 8): it has not turned in time.
        var (d, her, ai, _, asked) = Defender(Blocker, facing: 0, settle: 0);
        her.Controller.TryStart(T.Punch, force: true);
        var hit = FirstHit(d, ai);
        Assert.Equal(HitOutcome.Hit, hit!.Outcome);
        Assert.Equal(0, asked());
    }

    [Fact]
    public void Throws_and_unblockable_parts_are_never_blocked()
    {
        // KONCOMcomb_k_k_kfw is Unblockable: R-Block refuses before the roll is asked.
        var (d, her, ai, _, asked) = Defender(Blocker, distance: 12);
        her.Controller.TryStart(T.Kick3Fw, force: true);
        Assert.Equal(HitOutcome.Hit, FirstHit(d, ai)!.Outcome);
        Assert.Equal(0, asked());

        // The forward punch throw (range 12): thrown, never asked.
        (d, her, ai, _, asked) = Defender(Blocker, distance: 10);
        Assert.True(Throws.TryThrow(her, kick: false, running: false));
        d.Run(60);
        Assert.Same(her, ai.ThrownBy);
        Assert.Equal(0, asked());
    }

    [Fact]
    public void Block_roll_rates_match_the_profile_over_many_hits()
    {
        // 2,000 rolls of a thug's filter (BlockSkill Single 25 % alone).
        const int Rolls = 2000;
        var (_, her, ai, melee, _) = Defender(Profile(), settle: 0);
        int blocked = Enumerable.Range(0, Rolls).Count(_ => melee.BlockRoll(ai, her));
        double sigma = Math.Sqrt(Rolls * 0.25 * 0.75);
        Assert.InRange(blocked, Rolls * 0.25 - 4 * sigma, Rolls * 0.25 + 4 * sigma);

        // In the world: jabs at it standing in its combat idle (it notices nothing, so it takes up no guard of its own and
        // does not step in) are blocked 1 in 4 times.
        (var d, her, ai, melee, var asked) = Defender(Profile() with { Notice = 0 }, seed: 7, ground: new Nowhere());
        int hits = 0, blocks = 0;
        for (int i = 0; i < 200; i++)
        {
            her.Controller.TryStart(T.Punch, force: true);
            d.Run(40, w =>
            {
                foreach (var h in w.Hits.Where(h => h.Victim == ai))
                    if (h.Outcome == HitOutcome.Blocked) blocks++;
                    else hits++;
            });
            ai.SetHealth(ai.MaxHealth);
            her.Controller.Teleport(Vector3.Zero);
            ai.Controller.Teleport(new Vector3(0, 0, 8));
        }
        Assert.Equal(200, asked());
        Assert.Equal(200, hits + blocks);
        double s = Math.Sqrt(200 * 0.25 * 0.75);
        Assert.InRange(blocks, 50 - 4 * s, 50 + 4 * s);
    }

    [Fact]
    public void Passive_panicking_noncombatant_and_profileless_ais_never_block_by_roll()
    {
        var (d, her, ai, melee, _) = Defender(Blocker);
        Assert.True(melee.BlockRoll(ai, her));
        melee.Passive = true;
        Assert.DoesNotContain(true, Enumerable.Range(0, 100).Select(_ => melee.BlockRoll(ai, her)));
        her.Controller.TryStart(T.Punch, force: true);
        d.Run(10, _ => Assert.False(ai.Intent.Guard));   // a passive AI does not take up a guard either
        melee.Passive = false;
        melee.NeverBlock = true;   // what its owner sets while it panics or is a non-combatant
        Assert.DoesNotContain(true, Enumerable.Range(0, 100).Select(_ => melee.BlockRoll(ai, her)));

        var none = new MeleeAi(null, MeleeSettings.Normal, new Random(1));
        Assert.DoesNotContain(true, Enumerable.Range(0, 100).Select(_ => none.BlockRoll(ai, her)));
    }
}
