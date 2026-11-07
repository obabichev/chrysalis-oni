using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;
using G = OniNextgen.Simulation.CharacterController.StateGroup;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The death sweep (scripted-characters.md §10.1 R-DeadStaysDown, combat.md R-Death): every animation set of both data sets is
/// killed in every state a character can be in, by every kind of damage; each must end lying still. The real levels'
/// own geometry is covered by scripts/fights-check.sh (its "undead" anomaly).
/// </summary>
public class DeathSweepRealDataTests(ITestOutputHelper output)
{
    /// <summary>How long a body may take to come down (the longest throws run 180 ticks, then a knockdown).</summary>
    private const int SettleTicks = 420;

    private static CombatIntent Moving(Vector2 direction, bool jump = false, bool walk = false, bool crouch = false, bool guard = false) =>
        new(new MovementIntent(direction, Jump: jump, Walk: walk, Crouch: crouch), Guard: guard);

    private static readonly Vector2 Ahead = new(0, 1);

    private static TramAttack Part(T type, int damage, ushort hitLength = 10) =>
        new(default, 1f, AttackFlags.Unblockable, (ushort)damage, 0, 5, type, hitLength, 10, 0, 0, 0);

    private static bool Until(CombatDriver d, Func<bool> done, int limit)
    {
        for (int i = 0; i < limit; i++)
        {
            d.Run(1);
            if (done()) return true;
        }
        return false;
    }

    private static bool OffTheFloor(CombatDriver d, Fighter v, CombatIntent intent, int limit)
    {
        d.Hold(v, intent);
        return Until(d, () => !v.Controller.OnFloor, limit);
    }

    /// <summary>The states: each brings the victim <c>v</c> there, false when its class cannot (then the state is skipped). A "ledge" state runs on a raised floor.</summary>
    private static readonly (string Name, Func<CombatDriver, Fighter, Fighter, bool> Prepare)[] States =
    {
        ("stand", (d, _, _) => { d.Run(10); return true; }),
        ("crouch", (d, v, _) => { d.Hold(v, Moving(Vector2.Zero, crouch: true)); d.Run(30); return true; }),
        ("run", (d, v, _) => { d.Hold(v, Moving(new Vector2(1, 0))); d.Run(30); return true; }),
        ("walk", (d, v, _) => { d.Hold(v, Moving(new Vector2(1, 0), walk: true)); d.Run(30); return true; }),
        ("guard", (d, v, _) => { d.Hold(v, Moving(Vector2.Zero, guard: true)); d.Run(10); return true; }),
        ("jump-start", (d, v, _) => { d.Hold(v, Moving(Vector2.Zero, jump: true)); return Until(d, () => v.Controller.OnFloor && v.Controller.Animation.Type == T.Jump, 30); }),
        ("airborne", (d, v, _) => OffTheFloor(d, v, Moving(Vector2.Zero, jump: true), 60)),
        ("run-jump", (d, v, _) => { d.Hold(v, Moving(Ahead)); d.Run(30); return OffTheFloor(d, v, Moving(Ahead, jump: true), 30); }),
        ("touchdown", (d, v, _) =>
        {
            d.Hold(v, Moving(Vector2.Zero, jump: true));
            d.Run(5);
            d.Hold(v, CombatIntent.None);
            return Until(d, () => v.Controller.JustLanded, 200);
        }),
        ("punch", (d, v, _) => { d.Press(v, punch: true); d.Run(6); return v.Controller.Animation.IsAttack; }),
        ("kick", (d, v, _) => { d.Press(v, kick: true); d.Run(6); return v.Controller.Animation.IsAttack; }),
        ("hit", (d, v, a) => { v.TakeHit(a, Part(T.HitHead, 1)); d.Run(2); return true; }),
        ("stagger", (d, v, a) => { v.TakeHit(a, Part(T.HitHead, 1, 30)); d.Run(2); return v.Controller.Animation.Type is T.Stagger or T.StaggerBehind; }),
        ("knocked", (d, v, a) => { v.TakeHit(a, Part(T.KnockdownHead, 1)); d.Run(5); return true; }),
        ("lying", (d, v, a) =>
        {
            v.TakeHit(a, Part(T.KnockdownHead, 1));
            d.Hold(v, CombatIntent.None);
            return Until(d, () => CharacterController.Group(v.Controller.State) == G.Fallen && v.Controller.Frame >= v.Controller.Animation.FrameCount - 1, 200);
        }),
        ("getup", (d, v, a) =>
        {
            v.TakeHit(a, Part(T.KnockdownHead, 1));
            d.Hold(v, Moving(Ahead));
            return Until(d, () => v.Controller.Animation.FromState is S.FallenBack or S.FallenFront && v.Controller.Animation.ToState is not (S.FallenBack or S.FallenFront), 400);
        }),
        ("air-knocked", (d, v, a) =>
        {
            if (!OffTheFloor(d, v, Moving(Vector2.Zero, jump: true), 60)) return false;
            d.Hold(v, CombatIntent.None);
            v.TakeHit(a, Part(T.KnockdownHead, 1));
            d.Run(2);
            return !v.Controller.OnFloor;
        }),
        ("scripted", (d, v, _) => { v.Controller.PlayScripted(v.Controller.Moves.Animations.First(x => x.Type == T.Stand), 500, 0); d.Run(5); return v.Controller.ScriptLocked; }),
        ("driven", (d, v, _) => { v.Controller.Driven = true; d.Run(3); return true; }),
        ("thrown", (d, v, a) =>
        {
            a.Controller.Teleport(v.Position + new Vector3(0, 0, -7));
            a.Controller.SetFacing(0);
            v.Controller.SetFacing(MathF.PI);
            d.Run(2);
            if (!Throws.TryThrow(a, false, false)) return false;
            d.Run(4);
            return v.Controller.Animation.Has(AnimationFlags.ThrowTarget);
        }),
        ("throwing", (d, v, a) =>
        {
            a.Controller.Teleport(v.Position + new Vector3(0, 0, 7));
            a.Controller.SetFacing(MathF.PI);
            v.Controller.SetFacing(0);
            d.Run(2);
            if (!Throws.TryThrow(v, false, false)) return false;
            d.Run(4);
            return v.Controller.Animation.Has(AnimationFlags.ThrowSource);
        }),
        ("ledge-edge", (d, v, _) => { d.Run(10); return v.Controller.OnFloor; }),
        ("ledge-run-off", (d, v, _) => OffTheFloor(d, v, Moving(Ahead), 200)),
        ("ledge-walk-off", (d, v, _) => OffTheFloor(d, v, Moving(Ahead, walk: true), 400)),
    };

    /// <summary>The kinds of death: the eight hit types of the data's attacks come down to these zones (combat.md), a shot, a blast, a shot that knocks her far, the script commands.</summary>
    private static readonly (string Name, Action<Fighter, Fighter> Kill)[] Kills =
    {
        ("blow-head", (v, a) => v.TakeHit(a, Part(T.HitHead, 9999))),
        ("blow-body", (v, a) => v.TakeHit(a, Part(T.KnockdownBody, 9999))),
        ("blow-foot", (v, a) => v.TakeHit(a, Part(T.HitFootOuch, 9999))),
        ("shot", (v, a) => v.TakeShot(new ShotDamage(a, "x", 9999, 10, 1, ParticleDamageType.Normal, new Vector3(0, 0, -1), true))),
        ("far-shot", (v, a) => v.TakeShot(new ShotDamage(a, "x", 9999, 10, 40, ParticleDamageType.Normal, new Vector3(0, 0, 1), true))),
        ("blast", (v, a) => v.TakeShot(new ShotDamage(null, "x", 9999, 10, 1, ParticleDamageType.Blownup, new Vector3(0, 0, -1)))),
        ("set-health", (v, _) => v.SetHealth(0)),
        ("poison", (v, _) => v.TakeScriptDamage(9999)),
    };

    /// <summary>One run: the failure as text, or null when the body ends lying still.</summary>
    private static string? Sweep(FighterSetup setup, string state, Func<CombatDriver, Fighter, Fighter, bool> prepare, Action<Fighter, Fighter> kill, out bool reached)
    {
        bool ledge = state.StartsWith("ledge", StringComparison.Ordinal);
        var d = new CombatDriver(ledge ? BoxCollisionWorld.Flat().Add(new Vector3(-100, 0, -100), new Vector3(100, 30, 8)) : null);
        var victim = d.Add(new Vector3(0, ledge ? 30 : 0, 0), 0, Teams.Syndicate, setup, 5000);
        var attacker = d.Add(new Vector3(0, 0, 60), MathF.PI, Teams.Konoko, setup, 5000);
        d.Run(2);
        reached = prepare(d, victim, attacker);
        if (!reached) return null;
        d.Hold(victim, CombatIntent.None);
        kill(victim, attacker);
        Assert.False(victim.Alive);
        d.Run(SettleTicks);
        var c = victim.Controller;
        var at = victim.Position;
        d.Run(30);
        bool down = CharacterController.Group(c.State) == G.Fallen;
        bool still = Vector3.Distance(at, victim.Position) < 0.01f;
        return down && still && !victim.Collides ? null : $"{c.State}/{c.Animation.ShortName}{(still ? "" : " still moving")}";
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_animation_set_killed_in_every_state_ends_lying_still()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var seen = new HashSet<string>();
            var failures = new List<string>();
            int runs = 0;
            foreach (int number in data.LevelNumbers)
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                foreach (var (name, setup) in level.Setups)
                {
                    // Classes share their animation collections: one of each is enough.
                    if (!seen.Add(string.Join(',', setup.Moves.Animations.Select(a => a.ShortName).Order(StringComparer.Ordinal)))) continue;
                    foreach (var (state, prepare) in States)
                    foreach (var (kill, doKill) in Kills)
                    {
                        var failure = Sweep(setup, state, prepare, doKill, out bool reached);
                        if (reached) runs++;
                        if (failure is not null) failures.Add($"{name} {state}+{kill}: {failure}");
                    }
                }
            }
            output.WriteLine($"{set}: {seen.Count} animation sets, {runs} deaths, {failures.Count} not lying still");
            foreach (var f in failures.Take(60)) output.WriteLine($"  {f}");
            Assert.Empty(failures);
        }
    }

    /// <summary>
    /// Level 4's bomber before the door out (scripted-characters.md R-FireFlag): <c>mad_bomber_1</c>, team Switzerland, spawned at the
    /// fuse by <c>ambush_striker_1</c>, sent on <c>bomber_flee</c> by <c>mad_bomber_bait</c>. He fires from where he stands (he used to
    /// walk off to the flag, for ever on the real level), then runs, and the path's last point deletes him.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_4s_bomber_fires_where_he_stands_then_runs_and_is_deleted()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 4, Armory.Load(data));
            var placement = level.Placements.Single(p => p.Name == "mad_bomber_1");
            Assert.Equal((CharacterTeam.Switzerland, false), (placement.Team, placement.Unkillable));
            var floor = BoxCollisionWorld.Flat(placement.Position.Y);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true, ScriptSavePoints = true, Checkpoints = new MemoryCheckpointStore() });
            world.Start();
            Assert.True(world.Scripts.Execute("ai2_spawn mad_bomber_1").Ok);
            var bomber = world.Characters.Find(BslValue.Of("mad_bomber_1"))!;
            var start = bomber.Fighter.Position;
            Assert.True(world.Scripts.Execute("ai2_dopath mad_bomber_1 bomber_flee 1").Ok);
            for (int i = 0; i < 3000 && bomber.Brain is ScriptedBrain { Current.Index: < 2 }; i++) world.Step();
            for (int i = 0; i < 100; i++) world.Step();
            var brain = (ScriptedBrain)bomber.Brain;
            output.WriteLine($"{set}: index {brain.Current?.Index} shots {brain.ShotsFired}, moved {Vector3.Distance(start, bomber.Fighter.Position)}");
            Assert.Equal(2, brain.Current?.Index);
            Assert.True(brain.ShotsFired > 0, "he fires");
            Assert.True(Vector3.Distance(start, bomber.Fighter.Position) < 6, "he stands while he fires");
            for (int i = 0; i < 3000 && world.Characters.Find(BslValue.Of("mad_bomber_1")) is not null; i++) world.Step();
            Assert.Null(world.Characters.Find(BslValue.Of("mad_bomber_1")));
        }
    }

    /// <summary>
    /// The placed Unkillable characters: level 4 has none; those without a defeated function are story characters the
    /// scripts remove or end by other means, or fall under R-NoEndlessFight (<see cref="UnkillableRealDataTests"/>).
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_4_has_no_unkillable_character_and_the_others_are_known()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            var silent = new List<string>();
            foreach (int number in data.LevelNumbers)
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var unkillable = level.Placements.Where(p => p.Unkillable).ToList();
                if (number == 4) Assert.Empty(unkillable);
                silent.AddRange(unkillable.Where(p => p.Scripts.Defeated.Length == 0).Select(p => $"{number}:{p.Name}"));
            }
            output.WriteLine($"{set}: unkillable without a defeated function: {string.Join(" ", silent)}");
        }
    }
}
