using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using E = OniNextgen.Formats.Templates.ParticleEvent;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The weapons' particle classes on our engine, both data sets (docs/formats/particles.md §9, §11): the reachable set
/// loads and every reached event and action runs; the oracles of §11 run through a combat world on a flat floor with
/// synthetic Konoko fighters, the slot particles driven by hand (the weapons themselves come in Task 16).
/// </summary>
public class ParticleRealDataTests
{
    private sealed record Set(string Name, IReadOnlyDictionary<string, ParticleClassRecord> Records, IReadOnlyList<string> Roots,
        ImpactData Impacts)
    {
        public ParticleLibrary Library() => ParticleLibrary.Load(Records, Roots, Impacts);
    }

    private static IEnumerable<Set> Sets()
    {
        foreach (var (name, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var roots = WeaponCatalog.Load(data).Values.SelectMany(w => w.Data.Slots).Select(s => s.ClassName)
                .Distinct(StringComparer.Ordinal).ToList();
            yield return new Set(name, ParticleCatalog.Load(data.Globals), roots, ImpactDataLoader.Load(data.Globals));
        }
    }

    /// <summary>A slot particle of <paramref name="name"/> at the shooter's chest height, its barrel (+Y) along <paramref name="forward"/>.</summary>
    private static Particle Slot(CombatDriver d, string name, Fighter? owner, Vector3? forward = null) =>
        d.World.Particles.Create(d.World.Particles.Library.Find(name)!, new Vector3(0, 10, 0),
            ParticleMath.Frame(forward ?? Vector3.UnitZ, Vector3.UnitY), Vector3.Zero, owner, slot: true)!;

    private static List<Particle> Of(CombatDriver d, string name) =>
        d.World.Particles.Particles.Where(p => p.Alive && p.Class.Name == name).ToList();

    /// <summary>
    /// What may hurt (<see cref="ParticleClass.MayHurt"/>, the autosave's in-flight rule): the Mercury Bow's charge glow never does (level 19's snipers
    /// keep one alive at every tick, play-through 6), its bolt does, and so does the shell that fires it. Every class that damages may hurt.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_weapon_s_glow_may_not_hurt_its_shot_and_the_shell_of_it_may()
    {
        foreach (var set in Sets())
        {
            var library = set.Library();
            Assert.False(library.Find("w8_mbo_p03")!.MayHurt);
            Assert.False(library.Find("w8_mbo_e03")!.MayHurt);
            Assert.True(library.Find("w8_mbo_p01")!.MayHurt);
            Assert.True(library.Find("w8_mbo_e01")!.MayHurt);
            Assert.All(library.Classes.Where(c => c.Damages), c => Assert.True(c.MayHurt));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Reachable_set_is_160_classes_with_4_missing()
    {
        foreach (var set in Sets())
        {
            var (found, missing) = ParticleLibrary.Reachable(set.Records, set.Roots, set.Impacts);
            Assert.Equal(160, found.Count);
            Assert.Equal(new[] { "w2_sap_e04", "w3_phr_p08", "w6_vdg_e02", "w7_scc_e05" }, missing);
            var library = set.Library();
            Assert.Equal(160, library.Classes.Count);
            Assert.Equal(4, library.Warnings.Count);
            Assert.Contains(library.Warnings, w => w.Contains("w6_vdg_e02"));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_reached_event_and_action_is_implemented()
    {
        foreach (var set in Sets())
        {
            var library = set.Library();   // throws NotSupportedException for an action the engine does not run
            var events = library.Classes.SelectMany(c => c.Data.Events).Where(e => e.End > e.First).Select(e => e.Event).ToHashSet();
            var actions = library.Classes.SelectMany(c => c.Data.Actions).Select(a => a.Type).ToHashSet();
            Assert.Equal(15, events.Count);
            Assert.DoesNotContain(E.NewAttractor, events);
            Assert.Equal(49, actions.Count);
            // Every implemented action is reached by the weapons but those only environment and effect classes use (particles.md
            // §9) and SuperParticle (the Daodan particles of the classes' ONCP, not the weapons').
            var weaponActions = ParticleLibrary.Implemented.Where(a => a is not (ParticleActionType.GlassCharge or ParticleActionType.SuperParticle
                or ParticleActionType.RotateZ or ParticleActionType.MoveDrift or ParticleActionType.SetTextureTick
                or ParticleActionType.AttractGravity or ParticleActionType.SpiralTangent or ParticleActionType.KillBeyondPoint)).ToHashSet();
            Assert.True(weaponActions.SetEquals(actions),
                $"implemented but not reached: {string.Join(", ", weaponActions.Except(actions))}; " +
                $"reached but not implemented: {string.Join(", ", actions.Except(weaponActions))}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W1_tap_shot()
    {
        // w1_tap_e01 Pulse → one w1_tap_p01 at 900 u/s = 15 u/tick, 30 s = 1800 ticks; on a character: damage 8–10,
        // knockback 0.6–1.7, Normal, the shooter immune, then Chop.
        foreach (var set in Sets())
        {
            var d = new CombatDriver(null, null, set.Library());
            var shooter = d.Add(Vector3.Zero, 0);
            var victim = d.Add(new Vector3(0, 0, 60), MathF.PI, team: Teams.Syndicate);
            var slot = Slot(d, "w1_tap_e01", shooter);
            for (int shot = 0; shot < 8; shot++)
            {
                d.World.Particles.Send(slot, E.Pulse);
                var bolt = Assert.Single(Of(d, "w1_tap_p01"));
                Assert.Equal(15f, bolt.Velocity.Length(), 3);
                Assert.Equal(1800f, bolt.LifeLeft, 2);
                Assert.Same(shooter, bolt.Owner);

                d.RunUntil(() => !bolt.Alive, 20);
                var hit = victim.LastShot!;
                Assert.Equal((d.World.Tick, "w1_tap_p01", ParticleDamageType.Normal, shooter), (hit.Tick, hit.ParticleClass, hit.Type, hit.Owner));
                Assert.InRange(hit.Damage, 8, 10);
                float z = victim.Position.Z;
                d.Run(8);
                Assert.InRange(victim.Position.Z - z, 0.6f, 1.7f);
                d.Run(20);
            }
            Assert.Equal(200, shooter.Health);
            Assert.True(victim.Health <= 200 - 8 * 8);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W8_mbo_bolt()
    {
        // w8_mbo_e01 Pulse → w8_mbo_p01 at 6000 u/s = 100 u/tick for 0.75 s = 45 ticks; damage 60–80, MajorKnockdown, CanHitMultiple.
        foreach (var set in Sets())
        {
            var library = set.Library();
            var hit = library.Find("w8_mbo_p01")!.Data.ActionsOf(E.HitCharacter).Single(a => a.Type == ParticleActionType.DamageChar);
            Assert.Equal(ParticleValue.Int(1), hit.Inputs[5]);

            var d = new CombatDriver(null, null, library);
            var shooter = d.Add(Vector3.Zero, 0);
            var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);   // Inaccurate 1°: within 0.7 units of the line here
            d.World.Particles.Send(Slot(d, "w8_mbo_e01", shooter), E.Pulse);
            d.World.Particles.Send(Slot(d, "w8_mbo_e01", shooter, Vector3.UnitY), E.Pulse);   // straight up: nothing to hit
            var bolts = Of(d, "w8_mbo_p01");
            Assert.Equal(2, bolts.Count);
            Assert.All(bolts, b => Assert.Equal(100f, b.Velocity.Length(), 2));

            d.Run(1);   // 0 → 100 passes through her at 40
            Assert.False(bolts[0].Alive);
            var shot = victim.LastShot!;
            Assert.Equal((ParticleDamageType.MajorKnockdown, (T?)T.KnockdownHead), (shot.Type, shot.Reaction));
            Assert.InRange(shot.Damage, 60, 80);
            d.Run(43);
            Assert.True(bolts[1].Alive);   // 44 ticks: 4400 units up
            d.Run(1);
            Assert.False(bolts[1].Alive);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W5_sbg_ball_and_fragments()
    {
        // The ball: 150 u/s = 2.5 u/tick, gravity 0.5, Bounce 0.64/0.713; primed (released within 0.5 s) it explodes on
        // its first hit: blast r 10, Blownup, and 6 fragments on a 45° ring at 50 u/s that blast at r 40.
        foreach (var set in Sets())
        {
            var bouncing = new CombatDriver(null, null, set.Library());
            var held = Slot(bouncing, "w5_sbg_e01", null);
            bouncing.World.Particles.Send(held, E.Start);
            var ball = Assert.Single(Of(bouncing, "w5_sbg_p01"));
            Assert.Equal(2.5f, ball.Velocity.Length(), 3);
            Assert.False(ball.Primed);
            Vector3 before = ball.Velocity;
            bouncing.RunUntil(() =>
            {
                if (ball.LastHit is not null) return true;
                before = ball.Velocity;
                return false;
            }, 60);
            var falling = before - new Vector3(0, 0.5f * 0.06f, 0);   // this tick's gravity came before the bounce
            Assert.Equal(-falling.Y * 0.64f, ball.Velocity.Y, 3);
            Assert.Equal(falling.Z * 0.713f, ball.Velocity.Z, 3);
            Assert.True(ball.Alive);

            var d = new CombatDriver(null, null, set.Library());
            var shooter = d.Add(Vector3.Zero, 0);
            var victim = d.Add(new Vector3(0, 0, 70), MathF.PI, team: Teams.Syndicate);
            var slot = Slot(d, "w5_sbg_e01", shooter);
            d.World.Particles.Send(slot, E.Start);
            var primed = Assert.Single(Of(d, "w5_sbg_p01"));
            d.World.Particles.Send(slot, E.Stop);
            Assert.True(primed.Primed);
            var shots = new List<ShotEvent>();
            var fragments = new HashSet<Particle>();
            d.Run(300, w =>
            {
                shots.AddRange(w.Shots);
                foreach (var f in Of(d, "w5_sbg_p04"))
                    if (fragments.Add(f)) Assert.Equal(50f / 60, f.Velocity.Length(), 3);
            });

            Assert.False(primed.Alive);
            var blast = shots.First();
            Assert.Equal(("w5_sbg_p01", ParticleDamageType.Blownup, (T?)T.Blownup, victim), (blast.ParticleClass, blast.Type, blast.Reaction, blast.Victim));
            Assert.InRange(blast.Damage, 1, 32);
            Assert.Equal(6, fragments.Count);
            Assert.Contains(shots, s => s.ParticleClass == "w5_sbg_p04" && s.Victim == victim);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W4_psm_stream_every_15_ticks()
    {
        // Firing: w4_psm_p01a at once (R-EmitFirst), then every 0.25 s = 15 ticks at 300 u/s = 5 u/tick; the visual
        // spirals every 0.05 s = 3 ticks.
        foreach (var set in Sets())
        {
            var d = new CombatDriver(null, null, set.Library());
            var slot = Slot(d, "w4_psm_e01", d.Add(Vector3.Zero, 0));
            d.World.Particles.Send(slot, E.Start);
            var stream = new Dictionary<Particle, int>();
            var spirals = new HashSet<Particle>();
            d.Run(60, w =>
            {
                foreach (var p in Of(d, "w4_psm_p01a"))
                    if (stream.TryAdd(p, w.Tick)) Assert.Equal(5f, p.Velocity.Length(), 3);
                foreach (var p in Of(d, "w4_psm_p01")) spirals.Add(p);
            });

            Assert.Equal(new[] { 1, 16, 31, 46 }, stream.Values);
            Assert.All(stream.Keys, p => Assert.Same(slot, p.Link));
            Assert.Equal(20, spirals.Count);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W12_ba2_beam_is_unbroken_from_the_muzzle_while_it_fires()
    {
        // IsContrailEmitter: the emitter's own Contrail display runs to the particle it last emitted. Without it nothing
        // joined the muzzle to the chain, and with a target 40 units off (a particle dies there 3.4 ticks after it leaves,
        // a new one every 2.4) the beam was hardly ever drawn at all.
        foreach (var set in Sets())
        {
            var d = new CombatDriver(null, null, set.Library());
            var shooter = d.Add(Vector3.Zero, 0);
            d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);
            var emitter = Slot(d, "w12_ba2_e02", shooter);
            d.World.Particles.Send(emitter, E.Start);
            int drawn = 0, on = 0;
            d.Run(60, _ =>
            {
                if (emitter.Hidden) return;
                on++;
                if (d.World.Particles.Look(emitter).LinkPosition is { } link)
                {
                    drawn++;
                    Assert.Equal(emitter.Emitters[0].LastEmitted!.Position, link);
                }
            });
            Assert.Equal(42, on);        // 0.71 s, then the Lifetime list hides it
            Assert.InRange(drawn, 39, 42);   // from the first particle (tick 2) to the last
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W12_ba2_beam_every_2_4_ticks()
    {
        // w12_ba2_e02 Start: w12_ba2_p01 every 0.04 s = 2.4 ticks at 700 u/s for 0.71 s (42.6 ticks), each linked to the last.
        foreach (var set in Sets())
        {
            var d = new CombatDriver(null, null, set.Library());
            var emitter = Slot(d, "w12_ba2_e02", d.Add(Vector3.Zero, 0));
            d.World.Particles.Send(emitter, E.Start);
            var beam = new List<Particle>();
            d.Run(60, _ =>
            {
                foreach (var p in Of(d, "w12_ba2_p01"))
                    if (!beam.Contains(p)) beam.Add(p);
            });

            Assert.Equal(18, beam.Count);   // one at once (R-EmitFirst), then floor(41 / 2.4): the Lifetime list stops it on tick 43
            Assert.All(beam, p => Assert.Equal(700f / 60, p.Velocity.Length(), 3));
            Assert.Null(beam[0].Link);
            Assert.All(beam.Skip(1).Zip(beam), pair => Assert.Same(pair.Second, pair.First.Link));
            Assert.True(emitter.Hidden);
        }
    }
}
