using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-Hearing with the interim rule (ruling "Interim hearing", ai.md §2.2): range × acuity from the noise to the feet,
/// closed doors on the way to the eye, contact strength and place, the 6-in-240 promotion of unimportant noises.
/// </summary>
public class AiHearingTests
{
    private static readonly IBrain Idle = new DelegateBrain((_, _) => CombatIntent.None);

    private static AiNoise Noise(AiSoundType type, Vector3 at, float radius, Fighter? cause = null, Fighter? victim = null,
        AiNoiseSource source = AiNoiseSource.Script) => new(type, at, radius, cause, victim, 0, source);

    /// <summary>Konoko at the origin and a guard <paramref name="distance"/> ahead (+Z) on a flat floor, no doors.</summary>
    private static (CombatDriver D, Fighter Konoko, Fighter Guard) Pair(float distance, ICollisionWorld? level = null)
    {
        var d = new CombatDriver(level);
        var k = d.Add(Vector3.Zero, 0);
        var g = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate);
        d.Run(1);
        return (d, k, g);
    }

    private static readonly IReadOnlyList<DoorState> NoDoors = Array.Empty<DoorState>();

    [Fact]
    public void A_walk_at_30_is_not_heard_and_at_20_is()
    {
        var (_, k, far) = Pair(30);
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Unimportant, k.Position, 25, k, source: AiNoiseSource.Footstep), far, 1, NoDoors));
        Assert.Equal(30f, AiHearing.Reach(Noise(AiSoundType.Unimportant, k.Position, 25, k), far, NoDoors));

        var (_, k2, near) = Pair(20);
        var heard = Assert.Single(AiHearing.Hear(Noise(AiSoundType.Unimportant, k2.Position, 25, k2), near, 1, NoDoors));
        Assert.Equal((ContactKind.UnimportantSound, ContactStrength.Strong, k2), (heard.Kind, heard.Strength, heard.About));
    }

    [Fact]
    public void Acuity_multiplies_the_radius()
    {
        var (_, k, g) = Pair(30);
        var walk = Noise(AiSoundType.Unimportant, k.Position, 25, k);
        Assert.Single(AiHearing.Hear(walk, g, 2, NoDoors));      // 50
        Assert.Single(AiHearing.Hear(walk, g, 1.2f, NoDoors));   // 30
        Assert.Empty(AiHearing.Hear(walk, g, 1, NoDoors));
        var (_, k2, g2) = Pair(20);
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Unimportant, k2.Position, 25, k2), g2, 0.5f, NoDoors));   // 12.5
    }

    [Fact]
    public void Walls_do_not_block_in_5b_1()
    {
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 9), new Vector3(50, 60, 11));
        var (_, k, g) = Pair(20, wall);
        Assert.NotNull(wall.Cast(AiVision.Eye(k), AiVision.Eye(g)));
        Assert.Single(AiHearing.Hear(Noise(AiSoundType.Unimportant, k.Position, 25, k), g, 1, NoDoors));
    }

    /// <summary>
    /// The door world of <see cref="DoorTests"/> (Konoko at the origin, the doors' 20 × 30 quads across x −10..10), a
    /// guard at (0, 0, <paramref name="guardZ"/>) facing −Z.
    /// </summary>
    private static (LevelWorld World, Fighter Konoko, Fighter Guard) DoorWorld(float guardZ, params LevelDoor[] doors)
    {
        var world = DoorTests.World(null, doors);
        var guard = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(0, 0, guardZ), MathF.PI, Idle, Teams.Syndicate);
        world.Step();
        return (world, world.Player!, guard);
    }

    [Fact]
    public void A_closed_door_stops_footsteps_and_melee()
    {
        var (world, k, g) = DoorWorld(80, DoorTests.Door(1));
        var doors = world.Doors.All;
        Assert.True(doors[0].Closed);
        var at = new Vector3(0, 0, 60);
        foreach (var type in new[] { AiSoundType.Unimportant, AiSoundType.Interesting, AiSoundType.Danger, AiSoundType.Melee })
        {
            Assert.Null(AiHearing.Reach(Noise(type, k.Position, 1000, k), g, doors));
            Assert.Empty(AiHearing.Hear(Noise(type, k.Position, 1000, k), g, 1, doors));
            Assert.Single(AiHearing.Hear(Noise(type, at, 1000), g, 1, doors));          // on the guard's side
        }
        Assert.Equal(80f * 2, AiHearing.Reach(Noise(AiSoundType.Gunshot, k.Position, 1000, k), g, doors));
    }

    [Fact]
    public void A_closed_door_passes_a_300_gunshot_within_150()
    {
        var (world, _, g) = DoorWorld(80, DoorTests.Door(1));
        var doors = world.Doors.All;
        Assert.Equal(2f, doors[0].Door.Class!.AiSoundDistanceFactor);   // attenuation 0.5
        Assert.Single(AiHearing.Hear(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 80 - 149), 300), g, 1, doors));
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 80 - 151), 300), g, 1, doors));
    }

    [Fact]
    public void Two_closed_doors_quarter_the_reach()
    {
        var (world, _, g) = DoorWorld(100, DoorTests.Door(1), DoorTests.Door(2, z: 60));
        var doors = world.Doors.All;
        Assert.All(doors, d => Assert.True(d.Closed));
        Assert.Equal(74f * 4, AiHearing.Reach(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 26), 300), g, doors));
        Assert.Single(AiHearing.Hear(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 26), 300), g, 1, doors));
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 24), 300), g, 1, doors));
        Assert.Equal(50f * 2, AiHearing.Reach(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 50), 300), g, doors));   // one door
    }

    [Fact]
    public void An_open_or_opening_unblocking_door_passes_everything()
    {
        var (world, k, g) = DoorWorld(80, DoorTests.Door(1));
        var doors = world.Doors.All;
        var step = Noise(AiSoundType.Unimportant, k.Position, 100, k);
        Assert.Empty(AiHearing.Hear(step, g, 1, doors));
        world.Scripts.Execute("door_open 1");
        for (int i = 0; i < 10; i++) world.Step();
        Assert.Equal((DoorPhase.Opening, true), (doors[0].Phase, doors[0].Closed));   // still blocking
        Assert.Empty(AiHearing.Hear(step, g, 1, doors));
        for (int i = 0; i < 15; i++) world.Step();
        Assert.Equal((DoorPhase.Opening, false), (doors[0].Phase, doors[0].Closed));
        Assert.Equal(80f, AiHearing.Reach(step, g, doors));
        for (int i = 0; i < 30; i++) world.Step();
        Assert.Equal(DoorPhase.Open, doors[0].Phase);
        Assert.Single(AiHearing.Hear(step, g, 1, doors));
    }

    [Fact]
    public void Melee_or_gunshot_within_40_is_definite_and_otherwise_strong()
    {
        var (_, k, g) = Pair(100);
        var eye = AiVision.Eye(g);
        ContactStrength Strength(AiSoundType type, float fromEye) =>
            Assert.Single(AiHearing.Hear(Noise(type, eye - new Vector3(0, 0, fromEye), 150, k), g, 1, NoDoors)).Strength;
        Assert.Equal(ContactStrength.Definite, Strength(AiSoundType.Melee, 39));
        Assert.Equal(ContactStrength.Definite, Strength(AiSoundType.Gunshot, 39));
        Assert.Equal(ContactStrength.Strong, Strength(AiSoundType.Melee, 41));
        Assert.Equal(ContactStrength.Strong, Strength(AiSoundType.Gunshot, 41));
        Assert.Equal(ContactStrength.Strong, Strength(AiSoundType.Danger, 10));
        Assert.Equal(ContactStrength.Strong, Strength(AiSoundType.Interesting, 10));
        Assert.Equal(40f, AiKnowledge.DefiniteSoundDistance);
    }

    [Fact]
    public void A_noise_with_a_cause_is_placed_at_the_cause()
    {
        var (_, k, g) = Pair(100);
        var heard = Assert.Single(AiHearing.Hear(Noise(AiSoundType.Danger, new Vector3(0, 0, 60), 80, k, source: AiNoiseSource.Impact), g, 1, NoDoors));
        Assert.Equal((k, k.Position, ContactKind.DangerSound), (heard.About, heard.Where, heard.Kind));
        Assert.Equal(new Vector3(0, 0, 60), heard.Noise.Position);

        // Without a cause (or with one that has left the world) the contact is anonymous, at the noise.
        var anonymous = Assert.Single(AiHearing.Hear(Noise(AiSoundType.Danger, new Vector3(0, 0, 60), 80), g, 1, NoDoors));
        Assert.Equal((null, new Vector3(0, 0, 60)), (anonymous.About, anonymous.Where));

        // A dead cause is not heard [L]; the hearer never hears itself.
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Danger, g.Position, 80, g), g, 1, NoDoors));
        k.SetHealth(0);
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Danger, new Vector3(0, 0, 60), 80, k), g, 1, NoDoors));
    }

    [Fact]
    public void A_shout_names_the_shooter_not_the_victim()
    {
        // The shot victim's shout (gunshot 120 at the victim, the shooter as cause): a friend of the victim hears a strong
        // contact on the shooter at the shooter's place, and a strong one on the victim [L].
        var d = new CombatDriver();
        var konoko = d.Add(Vector3.Zero, 0);
        var victim = d.Add(new Vector3(0, 0, 200), MathF.PI, team: Teams.Syndicate);
        var friend = d.Add(new Vector3(30, 0, 260), MathF.PI, team: Teams.Syndicate);
        d.Run(1);
        var shout = Noise(AiSoundType.Gunshot, victim.Position, 120, konoko, victim, AiNoiseSource.Shout);
        var heard = AiHearing.Hear(shout, friend, 1, NoDoors);
        Assert.Equal(new Fighter?[] { konoko, victim }, heard.Select(h => h.About));
        Assert.Equal((konoko.Position, ContactStrength.Strong, ContactKind.GunshotSound), (heard[0].Where, heard[0].Strength, heard[0].Kind));
        Assert.Equal((victim.Position, ContactStrength.Strong), (heard[1].Where, heard[1].Strength));

        // The victim itself does not hear its own name, only the cause.
        Assert.Equal(new Fighter?[] { konoko }, AiHearing.Hear(shout, victim, 1, NoDoors).Select(h => h.About));

        // A melee hit close to the hearer: definite on the attacker, strong on the victim.
        var hit = Noise(AiSoundType.Melee, AiVision.Eye(friend) + new Vector3(0, 0, -20), 150, konoko, victim, AiNoiseSource.MeleeHit);
        Assert.Equal(new[] { ContactStrength.Definite, ContactStrength.Strong }, AiHearing.Hear(hit, friend, 1, NoDoors).Select(h => h.Strength));
    }

    [Fact]
    public void Unimportant_noises_are_ignored_until_six_from_one_cause_within_240()
    {
        Assert.Equal((6, 240), (UnimportantCounter.DefaultCount, UnimportantCounter.DefaultTicks));
        var (_, k, _) = Pair(10);
        var counter = new UnimportantCounter();
        // Six noises, each within 240 ticks of the one before: the sixth is promoted, then the count restarts.
        Assert.Equal(new[] { false, false, false, false, false, true, false },
            new[] { 0, 239, 478, 700, 900, 1139, 1200 }.Select(c => counter.Count(k, c, 6, 240)).ToArray());

        // A gap of 240 restarts the count.
        var gap = new UnimportantCounter();
        Assert.Equal(new[] { false, false, false, false, false, false, false, false, false, false, true },
            new[] { 0, 10, 20, 30, 40, 280, 290, 300, 310, 320, 330 }.Select(c => gap.Count(k, c, 6, 240)).ToArray());

        // The BSL variables set other numbers.
        var three = new UnimportantCounter();
        Assert.Equal(new[] { false, false, true }, new[] { 0, 50, 99 }.Select(c => three.Count(k, c, 3, 100)).ToArray());
    }

    [Fact]
    public void The_count_is_per_cause()
    {
        var d = new CombatDriver();
        var a = d.Add(Vector3.Zero, 0);
        var b = d.Add(new Vector3(20, 0, 0), 0);
        var counter = new UnimportantCounter();
        var promoted = new List<string>();
        for (int i = 0; i < 6; i++)
        {
            if (counter.Count(a, i * 10, 6, 240)) promoted.Add($"a{i}");
            if (counter.Count(b, i * 10 + 5, 6, 240)) promoted.Add($"b{i}");
            if (i < 5 && counter.Count(null, i * 10 + 7, 6, 240)) promoted.Add($"anonymous{i}");
        }
        Assert.Equal(new[] { "a5", "b5" }, promoted);

        var h1 = new StateHasher();
        counter.Hash(h1);
        var h2 = new StateHasher();
        new UnimportantCounter().Hash(h2);
        Assert.NotEqual(h1.Value, h2.Value);
    }

    [Fact]
    public void Kinds_follow_the_ai_sound_types()
    {
        Assert.Equal(new[] { ContactKind.UnimportantSound, ContactKind.InterestingSound, ContactKind.DangerSound, ContactKind.MeleeSound, ContactKind.GunshotSound },
            Enum.GetValues<AiSoundType>().Select(AiHearing.KindOf).ToArray());
    }

    [Fact]
    public void A_storm_of_forty_noises_is_heard_once_per_hearer_in_a_stable_order()
    {
        // Review Focus 3: forty noises of one tick from three causes (footsteps, hits naming victims, shots, shouts,
        // anonymous impacts) and three hearers. Each hearer gets, per noise it hears, at most one contact per character,
        // in emission order; the same storm gives the same answer again.
        var d = new CombatDriver();
        var causes = Enumerable.Range(0, 3).Select(i => d.Add(new Vector3(40 * i, 0, 0), 0)).ToArray();
        var hearers = Enumerable.Range(0, 3).Select(i => d.Add(new Vector3(40 * i, 0, 120), MathF.PI, team: Teams.Syndicate)).ToArray();
        d.Run(1);
        var types = Enum.GetValues<AiSoundType>();
        var storm = Enumerable.Range(0, 40).Select(i =>
        {
            var cause = i % 7 == 6 ? null : causes[i % 3];
            var victim = i % 4 == 1 ? hearers[(i / 4) % 3] : null;
            return new AiNoise(types[i % types.Length], new Vector3(10 * (i % 9), 0, 3 * i), 60 + 10 * (i % 15), cause, victim, 7,
                (AiNoiseSource)(i % 11));
        }).ToArray();

        List<(int Noise, Fighter? About)> Run(Fighter hearer)
        {
            var result = new List<(int, Fighter?)>();
            for (int i = 0; i < storm.Length; i++)
            {
                var heard = AiHearing.Hear(storm[i], hearer, 1, NoDoors);
                Assert.Equal(heard.Count, heard.Select(h => h.About).Distinct().Count());
                Assert.All(heard, h => Assert.Equal(storm[i], h.Noise));
                Assert.DoesNotContain(hearer, heard.Select(h => h.About));
                result.AddRange(heard.Select(h => (i, h.About)));
            }
            return result;
        }
        int total = 0;
        foreach (var hearer in hearers)
        {
            var first = Run(hearer);
            Assert.Equal(first, Run(hearer));
            Assert.Equal(first.OrderBy(x => x.Noise).ToList(), first);
            total += first.Count;
        }
        Assert.InRange(total, 20, 120);
    }
}
