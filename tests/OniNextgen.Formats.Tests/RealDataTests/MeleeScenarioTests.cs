using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The melee scenario check (5b-3 Task 11; spec §4, §5): the melee AI on level 1's real classes and MELE profiles on a
/// flat floor, compared with what the data predicts (ai.md §4.2, §8), both sets, fixed seeds. Statistical checks allow
/// 4 binomial σ, so they never flake.
/// </summary>
public class MeleeScenarioTests(ITestOutputHelper output)
{
    /// <summary>Level 1's classes, MELE profiles and difficulty columns.</summary>
    private sealed record Level1(IReadOnlyDictionary<string, FighterSetup> Setups, IReadOnlyDictionary<int, MeleeProfile> Profiles,
        IReadOnlyDictionary<Difficulty, DifficultyFactors> Columns)
    {
        public FighterSetup Konoko => Setups["konoko_generic"];

        /// <summary>MELE 39 for thug_wh_1, MELE 2 for striker_easy_1 (their placements' ids).</summary>
        public MeleeKit Kit(string className) =>
            MeleeKit.Compile(Profiles[className == "thug_wh_1" ? 39 : 2], Setups[className].Moves);
    }

    private static Level1 Load(GameData data)
    {
        using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
        return new Level1(level.Setups, level.MeleeProfiles, level.DifficultyColumns);
    }

    /// <summary>How many binomial σ the statistical checks allow.</summary>
    private const double Sigmas = 4;

    /// <summary>Asserts <paramref name="hits"/> of <paramref name="n"/> lies within <see cref="Sigmas"/> σ of probability <paramref name="p"/>.</summary>
    private static void Near(int hits, int n, double p, string what)
    {
        double sigma = Math.Sqrt(n * p * (1 - p));
        Assert.True(Math.Abs(hits - n * p) <= Sigmas * sigma + 1e-9,
            $"{what}: {hits} of {n} ({100.0 * hits / n:0.0} %), expected {100 * p:0.0} % ± {Sigmas * sigma / n * 100:0.0}");
    }

    /// <summary>Health enough that nobody dies in a scenario (blows still do their damage).</summary>
    private const int Lasting = 100_000;

    /// <summary>
    /// A melee AI of <paramref name="className"/> at <paramref name="at"/> facing Konoko (at the origin, facing +Z), both
    /// with <see cref="Lasting"/> health; the AI blocks by its block roll.
    /// </summary>
    private static (CombatWorld World, Fighter Her, Fighter Ai, MeleeAi Melee) Pair(Level1 l, string className, int seed, Vector3 at,
        MeleeSettings? settings = null, IBrain? her = null, MeleeTokens? tokens = null)
    {
        var world = new CombatWorld(BoxCollisionWorld.Flat());
        var konoko = world.Spawn(l.Konoko, Vector3.Zero, 0, her ?? IdleBrain.Instance, team: 0, health: Lasting);
        var melee = new MeleeAi(l.Kit(className), settings ?? MeleeSettings.Normal, new Random(seed)) { Tokens = tokens };
        var ai = world.Spawn(l.Setups[className], at, MathF.Atan2(-at.X, -at.Z), new DelegateBrain((w, self) => melee.Think(w, self, konoko)),
            Teams.Syndicate, health: Lasting);
        ai.BlockFilter = attacker => melee.BlockRoll(ai, attacker);
        return (world, konoko, ai, melee);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Technique_choice_follows_the_mele_weights()
    {
        // thug_wh_1 (MELE 39) and striker_easy_1 (MELE 2) 10 units in front of a standing Konoko, every technique open to
        // them (no tokens counted): over 400 seeds the first technique each starts follows the shares MeleeChooser.Weight
        // gives the same situation (ai.md §4.2 "Choosing a technique").
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data);
            foreach (string className in new[] { "thug_wh_1", "striker_easy_1" })
            {
                var first = new Dictionary<string, int>();
                Dictionary<string, double>? shares = null;
                for (int seed = 0; seed < 400; seed++)
                {
                    var (world, her, ai, melee) = Pair(l, className, seed, new Vector3(0, 0, 10));
                    if (shares is null)
                    {
                        var s = MeleeSituation.Of(ai, her, hasToken: true, 0);
                        var weights = melee.Kit!.Actions.ToDictionary(t => t.Name, t => (double)MeleeChooser.Weight(t, s, melee.Kit.Profile, new MeleeMemory(), null));
                        double sum = weights.Values.Sum();
                        shares = weights.ToDictionary(kv => kv.Key, kv => kv.Value / sum);
                    }
                    for (int i = 0; i < 5 && melee.Current is null; i++) world.Step();
                    string name = melee.Current?.Name ?? "-";
                    first[name] = first.GetValueOrDefault(name) + 1;
                }
                var predicted = shares!;
                output.WriteLine($"{set} {className}: " + string.Join(", ", predicted.Where(kv => kv.Value > 0)
                    .Select(kv => FormattableString.Invariant($"{kv.Key} {first.GetValueOrDefault(kv.Key)} ({100 * kv.Value:0.0} %)"))));
                Assert.Equal(400, first.Where(kv => predicted.ContainsKey(kv.Key)).Sum(kv => kv.Value));
                foreach (var (name, p) in predicted) Near(first.GetValueOrDefault(name), 400, p, $"{set} {className} {name}");
            }
        }
    }

    /// <summary>What <see cref="Jabs"/> counted.</summary>
    private sealed record Rolls(int Rolled, int Noticed, int DodgeRolls, int Dodges, int BlockAsks, int BlockRolls, int Damage,
        IReadOnlyList<int> HitDamage);

    /// <summary>
    /// Konoko punches (her Punch, started at once) at an AI of <paramref name="className"/> standing 8 units in front of
    /// her every 60 ticks, <paramref name="attacks"/> times; the AI has no token (none in its fight), so it only spaces,
    /// notices, dodges and blocks. Counts its rolls and reactions, the block rolls asked of it and the damage of her
    /// blows that landed on it.
    /// </summary>
    private static Rolls Jabs(Level1 l, string className, MeleeSettings settings, int attacks, int seed)
    {
        var (world, her, ai, melee) = Pair(l, className, seed, new Vector3(0, 0, 8), settings, tokens: new MeleeTokens { Count = 0 });
        int asks = 0, rolls = 0, damage = 0;
        ai.BlockFilter = attacker =>
        {
            asks++;
            bool blocked = melee.BlockRoll(ai, attacker);
            if (blocked) rolls++;
            return blocked;
        };
        var hits = new List<int>();
        for (int n = 0; n < attacks; n++)
        {
            var forward = new Vector3(ai.Forward.X, 0, ai.Forward.Y);
            her.Controller.Teleport(ai.Position + forward * 8);
            her.Controller.SetFacing(ai.Facing + MathF.PI);
            her.Controller.TryStart(AnimationType.Punch, force: true);
            damage = her.Controller.Animation.Attacks.Max(p => (int)p.Damage);
            for (int i = 0; i < 60; i++)
            {
                world.Step();
                hits.AddRange(world.Hits.Where(h => h.Victim == ai && h.Outcome != HitOutcome.Blocked).Select(h => h.Damage));
            }
        }
        return new Rolls(melee.Rolled, melee.Noticed, melee.DodgeRolls, melee.Dodges, asks, rolls, damage, hits);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Notice_dodge_and_block_rates_match_the_profile()
    {
        // Konoko punches at a guard 500 times per class (ai.md §4.2 "Defence"): it rolls once per punch and notices by its
        // Notice %, dodges by Dodge Base + Extra × min(damage / threshold, 1) of the noticed ones, and blocks by
        // BlockSkill Single % of the blows its stance would block.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data);
            foreach (string className in new[] { "thug_wh_1", "striker_easy_1" })
            {
                var r = Jabs(l, className, MeleeSettings.Normal, 500, 1);
                var p = l.Kit(className).Profile;
                double notice = p.Notice / 100.0, dodge = MeleeAi.DodgeChance(p, r.Damage, DifficultyFactors.Normal) / 100.0;
                output.WriteLine($"{set} {className}: rolled {r.Rolled}, noticed {r.Noticed}, dodge rolls {r.DodgeRolls} ({100 * dodge:0.0} % of noticed " +
                                 $"for damage {r.Damage}), dodges taken {r.Dodges}, block rolls {r.BlockRolls} of {r.BlockAsks} ({p.BlockSingle} %)");
                Assert.True(r.Rolled >= 450, $"{r.Rolled} rolled");
                Near(r.Noticed, r.Rolled, notice, $"{set} {className} notice");
                Near(r.DodgeRolls, r.Noticed, dodge, $"{set} {className} dodge");
                // The thug's only evade rolls forward, towards her: it never takes it (ai.md §4.2 "Defence"), it blocks.
                if (className == "thug_wh_1") Assert.Equal(0, r.Dodges);
                else Assert.InRange(r.Dodges, 1, r.DodgeRolls);
                Assert.True(r.BlockAsks >= 100, $"{r.BlockAsks} block rolls");
                Near(r.BlockRolls, r.BlockAsks, p.BlockSingle / 100.0, $"{set} {className} block");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void An_enemy_throws_when_in_range()
    {
        // striker_easy_1 (MELE 2, whose Low_Kick/Throw ends in Throw P_Front) 12 units in front of a standing Konoko, 60
        // seeds × 1,200 ticks: it throws her, and never starts a throw from beyond the throw's distance.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data);
            int thrown = 0, seeds = 0, starts = 0;
            float farthest = 0;
            var kinds = new SortedSet<string>(StringComparer.Ordinal);
            for (int seed = 0; seed < 60; seed++)
            {
                var (world, her, ai, melee) = Pair(l, "striker_easy_1", seed, new Vector3(0, 0, 12));
                bool any = false;
                int transitions = -1;
                for (int i = 0; i < 1200; i++)
                {
                    world.Step();
                    var c = ai.Controller;
                    if (c.Animation.Has(AnimationFlags.ThrowSource) && c.Transitions != transitions)
                    {
                        transitions = c.Transitions;
                        starts++;
                        kinds.Add($"{melee.Current?.Name} {c.Animation.Type}");
                        farthest = Math.Max(farthest, Vector2.Distance(ai.Ground, her.Ground));
                    }
                    if (her.Controller.Animation.Has(AnimationFlags.ThrowTarget)) any = true;
                }
                thrown += any ? 1 : 0;
                seeds++;
            }
            float reach = l.Kit("striker_easy_1").Actions.Where(t => t.Has(TechniqueTraits.Throw)).Max(t => t.ThrowDistance);
            output.WriteLine($"{set}: {starts} throws started in {seeds} seeds, {thrown} seeds threw her; farthest start {farthest:0.0} " +
                             $"(throw distance {reach:0.0}); {string.Join(", ", kinds)}");
            Assert.True(thrown >= 1);
            Assert.True(farthest <= reach, $"a throw started {farthest:0.0} units away");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Difficulty_scales_reactions_and_health_only()
    {
        // The Easy and Hard columns of ONGS (ai.md §4.5; ruling "Difficulty"): the notice, dodge and block rates scale by
        // their factors (capped at 100); the enemies' and the player's health by theirs; the damage of a blow and the
        // technique picked are the same at every difficulty — nothing else reads it.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data);
            Assert.Equal(new DifficultyFactors(0.7f, 0.6f, 0.8f, 1.2f, 1, 1.3f), l.Columns[Difficulty.Easy]);
            Assert.Equal(new DifficultyFactors(1.4f, 1.3f, 1.5f, 0.6f, 1.25f, 1), l.Columns[Difficulty.Hard]);
            foreach (string className in new[] { "thug_wh_1", "striker_easy_1" })
            {
                var p = l.Kit(className).Profile;
                var normal = Jabs(l, className, MeleeSettings.Normal, 300, 2);
                foreach (var difficulty in new[] { Difficulty.Easy, Difficulty.Hard })
                {
                    var f = l.Columns[difficulty];
                    var r = Jabs(l, className, new MeleeSettings(f), 300, 2);
                    output.WriteLine($"{set} {className} {difficulty}: noticed {r.Noticed}/{r.Rolled}, dodge rolls {r.DodgeRolls}/{r.Noticed}, " +
                                     $"blocked {r.BlockRolls}/{r.BlockAsks}; blow damage {string.Join(",", r.HitDamage.Distinct().Order())}");
                    Near(r.Noticed, r.Rolled, MeleeAi.NoticeChance(p, f) / 100.0, $"{set} {className} {difficulty} notice");
                    Near(r.DodgeRolls, r.Noticed, MeleeAi.DodgeChance(p, r.Damage, f) / 100.0, $"{set} {className} {difficulty} dodge");
                    Near(r.BlockRolls, r.BlockAsks, MeleeAi.BlockChance(p, 1, f) / 100.0, $"{set} {className} {difficulty} block");
                    Assert.Equal(normal.HitDamage.Distinct().Order(), r.HitDamage.Distinct().Order());
                    // The same seeds pick the same first techniques.
                    for (int seed = 0; seed < 20; seed++)
                    {
                        string First(MeleeSettings settings)
                        {
                            var (world, _, _, melee) = Pair(l, className, seed, new Vector3(0, 0, 10), settings);
                            for (int i = 0; i < 5 && melee.Current is null; i++) world.Step();
                            return melee.Current?.Name ?? "-";
                        }
                        Assert.Equal(First(MeleeSettings.Normal), First(new MeleeSettings(f)));
                    }
                }
            }

            // Health: Konoko and a thug (Bay2_Thug_1, thug_wh_1) created at each difficulty.
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var health = new Dictionary<Difficulty, (int Player, int Enemy)>();
            foreach (var difficulty in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            {
                var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false, Difficulty = difficulty });
                world.Start();
                var thug = world.Characters.Spawn("Bay2_Thug_1", force: true)!;
                health[difficulty] = (world.Player!.MaxHealth, thug.Fighter.MaxHealth);
                Assert.Equal(l.Columns[difficulty], ((ScriptedBrain)thug.Brain).Melee.Settings.Difficulty);
            }
            output.WriteLine($"{set} health (player, thug): " + string.Join(", ", health.Select(kv => $"{kv.Key} {kv.Value}")));
            Assert.Equal((DifficultyRules.ScaleHealth(health[Difficulty.Normal].Player, 1.3f), health[Difficulty.Normal].Enemy), health[Difficulty.Easy]);
            Assert.Equal((health[Difficulty.Normal].Player, DifficultyRules.ScaleHealth(health[Difficulty.Normal].Enemy, 1.25f)), health[Difficulty.Hard]);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Dazed_and_get_up_follow_the_profile()
    {
        // 40 knockdowns per class (ruling "Daze and get-up"; ai.md §4.2 "Down and up"): the daze lasts a time in the
        // class's [DazedMin, DazedMax) (the profile's dazed frames are never used); Konoko 12 units from where it lies, in
        // front for even seeds and behind for odd ones: strikers get up with their get-up kicks, thugs (none in MELE 39)
        // forwards.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data);
            foreach (string className in new[] { "thug_wh_1", "striker_easy_1" })
            {
                var stats = l.Setups[className].Stats;
                var lengths = new List<int>();
                var ups = new SortedDictionary<string, int>(StringComparer.Ordinal);
                for (int seed = 0; seed < 40; seed++)
                {
                    var (world, her, ai, melee) = Pair(l, className, seed, new Vector3(0, 0, 10));
                    ai.Controller.TryStart(AnimationType.KnockdownHead, force: true);
                    for (int i = 0; i < 200 && melee.DazedUntil < 0; i++) world.Step();
                    lengths.Add(melee.DazedUntil - world.Tick);
                    var forward = new Vector3(ai.Forward.X, 0, ai.Forward.Y);
                    her.Controller.Teleport(ai.Position + forward * (seed % 2 == 0 ? 12 : -12));
                    string up = "?";
                    for (int i = 0; i < 300 && Reactions.StanceOf(ai.Controller) == Stance.Fallen; i++)
                    {
                        world.Step();
                        if (melee.Activity.StartsWith("getting up", StringComparison.Ordinal)) up = melee.Activity;
                    }
                    ups[up] = ups.GetValueOrDefault(up) + 1;
                }
                output.WriteLine($"{set} {className}: dazed {lengths.Min()}–{lengths.Max()} (class {stats.DazedMin}–{stats.DazedMax}); " +
                                 string.Join(", ", ups.Select(kv => $"{kv.Key} ×{kv.Value}")));
                Assert.All(lengths, n => Assert.InRange(n, stats.DazedMin, stats.DazedMax - 1));
                if (className == "striker_easy_1") Assert.Contains(ups.Keys, k => k.StartsWith("getting up Getup Kick", StringComparison.Ordinal));
                else Assert.Equal(new[] { "getting up" }, ups.Keys);
            }
        }
    }

    /// <summary>A Konoko who stands, and gets up at once (forwards) when knocked down.</summary>
    private static readonly IBrain GetsUp = new DelegateBrain((_, self) =>
        new CombatIntent(new MovementIntent(Reactions.StanceOf(self.Controller) == Stance.Fallen ? new Vector2(0, 1) : Vector2.Zero)));

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Group_fights_keep_at_most_two_attackers()
    {
        // Ruling D8 (ai.md §4.2 "Tokens and spacing"): four thug_wh_1 round a standing Konoko for 3,000 ticks share her
        // two attack tokens: never more than two attacks or throws playing at once; each of them attacks; those waiting
        // keep to their spacing band (MELE 39: advance to 25, retreat to 30 units). Knocked down, she gets up at once.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data);
            var world = new CombatWorld(BoxCollisionWorld.Flat());
            var her = world.Spawn(l.Konoko, Vector3.Zero, 0, GetsUp, team: 0, health: Lasting);
            var kit = l.Kit("thug_wh_1");
            var thugs = new List<(Fighter Ai, MeleeAi Melee)>();
            for (int i = 0; i < 4; i++)
            {
                float angle = MathF.PI / 2 * i;
                var melee = new MeleeAi(kit, MeleeSettings.Normal, new Random(10 + i)) { Tokens = world.MeleeTokens };
                var ai = world.Spawn(l.Setups["thug_wh_1"], new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * 30, angle + MathF.PI,
                    new DelegateBrain((w, self) => melee.Think(w, self, her)), Teams.Syndicate, health: Lasting);
                ai.BlockFilter = attacker => melee.BlockRoll(ai, attacker);
                thugs.Add((ai, melee));
            }
            var attacked = new HashSet<Fighter>();
            int most = 0, waitingTicks = 0;
            float waitingDistance = 0;
            for (int tick = 0; tick < 3000; tick++)
            {
                world.Step();
                var attacking = thugs.Where(t => MeleeAi.Attacking(t.Ai)).Select(t => t.Ai).ToList();
                most = Math.Max(most, attacking.Count);
                attacked.UnionWith(attacking);
                Assert.True(attacking.Count <= 2, $"{set}: {attacking.Count} attacking at tick {world.Tick}");
                foreach (var (ai, _) in thugs.Where(t => !world.MeleeTokens.Holds(t.Ai) && !MeleeAi.Attacking(t.Ai)))
                {
                    waitingTicks++;
                    waitingDistance += Vector2.Distance(ai.Ground, her.Ground);
                }
            }
            float mean = waitingDistance / Math.Max(waitingTicks, 1);
            output.WriteLine($"{set}: at most {most} attacking; {attacked.Count} thugs attacked; waiting thugs {mean:0.0} units away on average");
            Assert.Equal(2, most);
            Assert.Equal(4, attacked.Count);
            Assert.InRange(mean, 20, 50);
        }
    }

    /// <summary>
    /// The duel check's Konoko (scripts/duel-check.sh's cycle, 295 ticks, repeated) towards <paramref name="partner"/>:
    /// forward 40 ticks, punch ×3, crouch + kick, kick ×2, forward + punch (a throw when close), with pauses between;
    /// she always faces it.
    /// </summary>
    private static IBrain DuelKonoko(Func<Fighter?> partner) => new DelegateBrain((w, self) =>
    {
        var to = partner() is { } p ? p.Ground - self.Ground : new Vector2(0, 1);
        var toward = to.LengthSquared() > 1e-6f ? Vector2.Normalize(to) : new Vector2(0, 1);
        int t = w.Tick % 295;
        bool forward = t < 40 || t == 293;
        return new CombatIntent(new MovementIntent(forward ? toward : Vector2.Zero, Crouch: t == 111, Face: to), Punch: t is 40 or 49 or 70 or 293,
            Kick: t is 111 or 162 or 173, Target: partner());
    });

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_attack_press_launches_the_intended_move()
    {
        // Final review I1: in the duel check's situation, the techniques whose presses depend on state and facing —
        // striker_easy_1's Jump Kick (JumpUp, J_K), Punch Back and Kick_Back (CloseBack, PB/KB) and its Stagger Combos
        // (Crouch, C_KF, Stand, …), thug_wh_1's punch and kick combos after its low blocks — 10 seeds × 1,800 ticks: every
        // attack the AI launches for an attack move is that move's type, a jump attack starts in the air, and a direction
        // attack starts within 15 degrees (+ 5 for her movement) of the facing that puts her on its side [L].
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data);
            foreach (var (className, names) in new[]
                     {
                         ("striker_easy_1", new[] { "Jump Kick", "Punch Back", "Kick_Back", "Stagger Combo 1", "Stagger Combo 2" }),
                         ("thug_wh_1", new[] { "Punch_Cmbo", "Kick_Cmbo", "Low Kick" }),
                     })
            {
                var full = l.Profiles[className == "thug_wh_1" ? 39 : 2];
                var profile = full with { Actions = full.Actions.Where(t => names.Contains(t.Name)).ToList() };
                var kit = MeleeKit.Compile(profile, l.Setups[className].Moves);
                Assert.Equal(names.Length, kit.Actions.Count);
                int launched = 0;
                var wrong = new List<string>();
                for (int seed = 0; seed < 10; seed++)
                {
                    var world = new CombatWorld(BoxCollisionWorld.Flat());
                    Fighter? enemy = null;
                    var her = world.Spawn(l.Konoko, Vector3.Zero, 0, DuelKonoko(() => enemy), team: 0, health: Lasting);
                    var melee = new MeleeAi(kit, MeleeSettings.Normal, new Random(seed));
                    var ai = world.Spawn(l.Setups[className], new Vector3(0, 0, 30), MathF.PI, new DelegateBrain((w, self) => melee.Think(w, self, her)),
                        Teams.Syndicate, health: Lasting);
                    ai.BlockFilter = attacker => melee.BlockRoll(ai, attacker);
                    enemy = ai;
                    int transitions = ai.Controller.Transitions;
                    for (int i = 0; i < 1800; i++)
                    {
                        world.Step();
                        var c = ai.Controller;
                        if (c.Transitions == transitions) continue;
                        transitions = c.Transitions;
                        if (!c.Animation.IsAttack || c.Animation.Has(AnimationFlags.ThrowTarget) || melee.Current is not { } t || t.Moves[melee.MoveIndex] is not { Source.Kind: MeleeMoveKind.Attack } move)
                            continue;
                        var input = move.Input!.Value;
                        launched++;
                        var to = Vector2.Normalize(her.Ground - ai.Ground);
                        float want = MathF.Atan2(to.X, to.Y) - MeleeKit.DirectionDegrees(input.Direction) * MathF.PI / 180;
                        float off = MathF.Abs(MathF.IEEERemainder(c.Facing - want, 2 * MathF.PI)) * 180 / MathF.PI;
                        string? why = c.Animation.Type != input.Type ? $"{c.Animation.Type}"
                            : input.Jump && c.OnFloor ? "on the floor"
                            : input.Direction is MoveDirection.Back or MoveDirection.Left or MoveDirection.Right && off > 20 ? $"{off:0} degrees off"
                            : null;
                        if (why is not null) wrong.Add($"{t.Name} {move.Source.Name}: {why}");
                    }
                }
                output.WriteLine($"{set} {className}: {launched} attacks launched; wrong: {string.Join(", ", wrong)}");
                Assert.True(launched >= 50, $"{launched} launched");
                Assert.Empty(wrong);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_connect_test_agrees_with_landed_hits()
    {
        // Spec §5 risk "Melee intersection test" (ruling "The connect test"): thug_wh_1 and striker_easy_1 in the duel
        // check's situation — Konoko coming at them with the duel script — 20 seeds × 1,800 ticks each: of the techniques
        // whose first damaging move they start and play out (not cut short by a blow of hers), at least 80 % land or are
        // blocked (a hit or block by that animation, or she is thrown): the move the connect test predicted to reach did.
        // Only attacks that launched the move the connect test judged count (final review I1); others are listed apart.
        // Measured 82.6 % (thug, 90 of 109) and 88.1 % (striker, 119 of 135), both sets; the spec's 90 % is not reached
        // (ruling "The connect test": the rest are blows she walks out of after running in, or trades at close range).
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data);
            foreach (string className in new[] { "thug_wh_1", "striker_easy_1" })
            {
                int started = 0, connected = 0, cut = 0;
                var misses = new SortedDictionary<string, int>(StringComparer.Ordinal);
                var wrong = new SortedDictionary<string, int>(StringComparer.Ordinal);
                for (int seed = 0; seed < 20; seed++)
                {
                    Fighter? enemy = null;
                    var (world, her, ai, melee) = Pair(l, className, seed, new Vector3(0, 0, 30), her: DuelKonoko(() => enemy));
                    enemy = ai;
                    int watching = -1, counted = -1;
                    bool landed = false, interrupted = false;
                    string what = "";
                    void Settle()
                    {
                        if (interrupted) cut++;
                        else if (landed) connected++;
                        else misses[what] = misses.GetValueOrDefault(what) + 1;
                        if (!interrupted) started++;
                        watching = -1;
                    }
                    for (int i = 0; i < 1800; i++)
                    {
                        world.Step();
                        var c = ai.Controller;
                        if (watching >= 0 && c.Transitions != watching) Settle();
                        if (watching < 0 && melee.Current is { } t && melee.MoveIndex == t.FirstDamagingMove && MeleeAi.Attacking(ai)
                            && !c.Animation.Has(AnimationFlags.ThrowTarget) && c.Transitions != counted)
                        {
                            counted = c.Transitions;
                            // Only an attack that launched the move the connect test judged counts; others are listed apart.
                            if (c.Animation.Type != t.Moves[t.FirstDamagingMove].Input!.Value.Type)
                            {
                                string key = $"{t.Name}/{c.Animation.Type}";
                                wrong[key] = wrong.GetValueOrDefault(key) + 1;
                                continue;
                            }
                            watching = c.Transitions;
                            landed = false;
                            interrupted = true;
                            what = $"{t.Name}/{c.Animation.Type}";
                        }
                        if (watching < 0) continue;
                        if (world.Hits.Any(h => h.Attacker == ai && h.Victim == her) || her.Controller.Animation.Has(AnimationFlags.ThrowTarget))
                            landed = true;
                        // Played out: the animation reached the end of its active frames (a blow or block stun of hers cuts it short).
                        if (c.Transitions == watching) interrupted = c.PoseFrame < c.Animation.Attacks.Select(p => (int)p.End).DefaultIfEmpty(0).Max();
                    }
                    if (watching >= 0) Settle();
                }
                output.WriteLine($"{set} {className}: {connected} of {started} predicted attacks landed or were blocked ({100.0 * connected / started:0.0} %), " +
                                 $"{cut} cut short by her blows; missed: {string.Join(", ", misses.Select(kv => $"{kv.Key} ×{kv.Value}"))}; " +
                                 $"another move launched: {string.Join(", ", wrong.Select(kv => $"{kv.Key} ×{kv.Value}"))}");
                Assert.True(started >= 100, $"{started} started");
                Assert.True(connected >= 0.8 * started, $"{set} {className}: {connected} of {started}");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Retry_during_a_melee_fight_equals_a_fresh_load_at_that_save_point()
    {
        // Review Focus 1: level 1 entered at save point 4 (past the training), three of its thugs set on Konoko; mid-fight
        // the level saves point 4 again; a retry from it and a fresh load from a copy of the store, the same thugs set on
        // her, stay hash-equal tick for tick for 600 ticks while the first fight goes on beside them.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            string[] gang = { "Final_Thug_3", "WH_Thug_A", "Final_Thug_5" };
            LevelWorld Gang(ICheckpointStore store)
            {
                var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { SavePoint = 4, ScriptSavePoints = true, Checkpoints = store, AutoDismissModals = true });
                world.Start();
                world.Scripts.Execute("chr_invincible 0 1");
                foreach (string name in gang)
                {
                    world.Characters.Spawn(name, force: true);
                    world.Characters.Find(BslValue.Of(name))!.Fighter.Controller.Teleport(world.Player!.Position + new Vector3(20 * Array.IndexOf(gang, name) - 20, 0, 25));
                    world.Scripts.Execute($"ai2_attack {name} 0");
                }
                return world;
            }
            var store = new MemoryCheckpointStore();
            var first = Gang(store);
            for (int i = 0; i < 300; i++) first.Step();
            var brains = gang.Select(n => (ScriptedBrain)first.Characters.Find(BslValue.Of(n))!.Brain).ToList();
            Assert.Contains(brains, b => b.Melee.Current is not null || b.Melee.DazedUntil >= 0);
            Assert.True(first.Scripts.Execute("save_game 4 autosave").Ok);
            Assert.Equal(4, store.Latest(1));

            var retry = Gang(store);
            var fresh = Gang(OniNextgen.Formats.Tests.Simulation.CheckpointTests.Copy(store));
            Assert.Equal(fresh.StateHash(), retry.StateHash());
            int fighting = 0;
            for (int i = 0; i < 600; i++)
            {
                first.Step();
                retry.Step();
                fresh.Step();
                Assert.Equal(fresh.StateHash(), retry.StateHash());
                fighting = Math.Max(fighting, retry.Ai.Ais.Count(a => a.Brain.Melee.Target is not null));
            }
            output.WriteLine($"{set}: retry and fresh load equal for 600 ticks, at most {fighting} thugs fighting hand to hand; hash {retry.StateHash():x16}");
            Assert.Equal(3, fighting);
            Assert.Equal(0, retry.Log.Errors);
        }
    }
}
